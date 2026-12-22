using System.Globalization;
using System.Text;

namespace Aethervents.Core.Sensors;

/// <summary>Media y pico de un sensor durante un minuto.</summary>
public readonly record struct MinuteValue(float Avg, float Max);

/// <summary>Resumen de un minuto (<see cref="MinuteUtc"/> es su comienzo).</summary>
public sealed record MinuteRecord(DateTimeOffset MinuteUtc, IReadOnlyDictionary<string, MinuteValue> Values);

/// <summary>
/// Junta las lecturas de cada minuto (D1). Solo guarda lo que interesa ver días después: temperaturas,
/// ventiladores, cargas y consumos. Las frecuencias y los voltajes ocuparían mucho y casi nadie los mira.
/// </summary>
public sealed class MinuteAggregator
{
    private readonly Dictionary<string, (double Sum, int Count, float Max)> _current = new(StringComparer.Ordinal);
    private DateTimeOffset? _minute;
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);

    public static bool IsKept(SensorKind kind) =>
        kind is SensorKind.Temperature or SensorKind.Fan or SensorKind.Control or SensorKind.Load or SensorKind.Power;

    /// <summary>Añade una lectura. Si ya es de un minuto posterior, devuelve el resumen del minuto anterior.</summary>
    public MinuteRecord? Add(SensorSnapshot snapshot)
    {
        var minute = Floor(snapshot.TakenAtUtc);
        MinuteRecord? finished = null;
        if (_minute is { } current && minute > current)
            finished = Flush();
        _minute ??= minute;
        if (minute < _minute)
        {
            // La hora del sistema fue hacia atrás. Un ajuste pequeño se ignora hasta alcanzarla; con uno grande
            // (se corrigió una fecha mal puesta) se empieza de nuevo, o no se guardaría nada durante horas.
            if (_minute.Value - minute <= ClockTolerance)
                return finished;
            finished = Flush();
            _minute = minute;
        }

        foreach (var reading in snapshot.Sensors)
        {
            if (!IsKept(reading.Kind) || reading.Value is not { } value || float.IsNaN(value))
                continue;
            _current[reading.Id] = _current.TryGetValue(reading.Id, out var acc)
                ? (acc.Sum + value, acc.Count + 1, Math.Max(acc.Max, value))
                : (value, 1, value);
        }
        return finished;
    }

    /// <summary>Resumen del minuto en curso (aunque no haya terminado), o null si no hay nada.</summary>
    public MinuteRecord? Flush()
    {
        if (_minute is not { } minute)
            return null;
        _minute = null;
        if (_current.Count == 0)
            return null;
        var values = _current.ToDictionary(p => p.Key, p => new MinuteValue((float)(p.Value.Sum / p.Value.Count), p.Value.Max), StringComparer.Ordinal);
        _current.Clear();
        return new MinuteRecord(minute, values);
    }

    private static DateTimeOffset Floor(DateTimeOffset at)
    {
        var utc = at.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, TimeSpan.Zero);
    }
}

/// <summary>
/// Historial largo en disco: un archivo por día (UTC) en la carpeta del servicio. Cada archivo empieza con «AVH1»
/// y es una lista de registros: el nombre de un sensor nuevo (con su número) o un minuto con los valores de cada número.
/// Unos 2 MB al día en un equipo normal. Si el servicio se corta a mitad de un registro, al abrir se recorta lo roto.
/// Escribir y borrar no es seguro entre hilos: quien lo use debe protegerlo. <see cref="Query"/> solo lee los archivos
/// y se puede llamar a la vez que se escribe.
/// </summary>
public sealed class HistoryStore(string folder)
{
    private static readonly byte[] Magic = "AVH1"u8.ToArray();
    private const byte IdRecord = 1;
    private const byte MinuteRecordType = 2;

    private DateOnly? _openDay;
    private Dictionary<string, ushort> _ids = new(StringComparer.Ordinal);

    public string Folder { get; } = folder;

    /// <summary>Tramo de cada punto para que la gráfica tenga entre 60 y 340 puntos.</summary>
    public static int BucketSeconds(int rangeSeconds) => rangeSeconds switch
    {
        <= 3600 => 60,
        <= 86400 => 300,
        _ => 1800,
    };

    public void Append(MinuteRecord record)
    {
        var day = DateOnly.FromDateTime(record.MinuteUtc.UtcDateTime);
        string path = PathFor(day);
        if (_openDay != day)
        {
            Directory.CreateDirectory(Folder);
            _ids = Repair(path);
            _openDay = day;
        }

        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            if (!File.Exists(path))
                writer.Write(Magic);
            var known = record.Values.Where(v => _ids.ContainsKey(v.Key) || _ids.Count < ushort.MaxValue).ToArray();
            foreach (var (id, _) in known)
            {
                if (_ids.ContainsKey(id))
                    continue;
                ushort index = (ushort)_ids.Count;
                writer.Write(IdRecord);
                writer.Write(index);
                writer.Write(id);
                _ids[id] = index;
            }
            writer.Write(MinuteRecordType);
            writer.Write(record.MinuteUtc.ToUnixTimeSeconds());
            writer.Write((ushort)known.Length);
            foreach (var (id, value) in known)
            {
                writer.Write(_ids[id]);
                writer.Write(value.Avg);
                writer.Write(value.Max);
            }
        }

        // Un solo escrito por minuto: si se corta, queda un trozo que se recorta al abrir.
        try
        {
            using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            buffer.Position = 0;
            buffer.CopyTo(file);
        }
        catch
        {
            // Los números de los sensores nuevos quizá no han llegado al disco: se vuelven a leer la próxima vez.
            _openDay = null;
            throw;
        }
    }

    /// <summary>Media y pico de cada sensor por tramos de <paramref name="bucketSeconds"/> entre dos instantes.</summary>
    public SensorHistory Query(IReadOnlyList<string> sensorIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, int bucketSeconds)
    {
        bucketSeconds = Math.Max(60, bucketSeconds);
        long from = fromUtc.ToUnixTimeSeconds();
        long to = toUtc.ToUnixTimeSeconds();
        int buckets = (int)Math.Max(0, (to - from + bucketSeconds - 1) / bucketSeconds);
        var wanted = sensorIds.Distinct(StringComparer.Ordinal).Take(SensorHistoryBuffer.MaxSensorsPerRequest).ToArray();
        var sums = wanted.Select(_ => new double[buckets]).ToArray();
        var counts = wanted.Select(_ => new int[buckets]).ToArray();
        var maxes = wanted.Select(_ => Enumerable.Repeat(float.NaN, buckets).ToArray()).ToArray();

        var firstDay = DateOnly.FromDateTime(fromUtc.UtcDateTime);
        var lastDay = DateOnly.FromDateTime(toUtc.UtcDateTime);
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            string path = PathFor(day);
            if (!File.Exists(path))
                continue;
            ReadFile(path, (minute, values) =>
            {
                if (minute < from || minute >= to)
                    return;
                int b = (int)((minute - from) / bucketSeconds);
                for (int s = 0; s < wanted.Length; s++)
                {
                    if (!values.TryGetValue(wanted[s], out var v))
                        continue;
                    sums[s][b] += v.Avg;
                    counts[s][b]++;
                    maxes[s][b] = float.IsNaN(maxes[s][b]) ? v.Max : Math.Max(maxes[s][b], v.Max);
                }
            });
        }

        var series = wanted.Select((id, s) => new SensorSeries(id,
            Enumerable.Range(0, buckets).Select(b => counts[s][b] == 0 ? (float?)null : (float)(sums[s][b] / counts[s][b])).ToArray(),
            Enumerable.Range(0, buckets).Select(b => float.IsNaN(maxes[s][b]) ? (float?)null : maxes[s][b]).ToArray())).ToArray();
        return new SensorHistory(DateTimeOffset.FromUnixTimeSeconds(from + (long)buckets * bucketSeconds), bucketSeconds * 1000, series);
    }

    /// <summary>Borra los días anteriores al límite.</summary>
    public void Prune(DateTimeOffset nowUtc, int retentionDays)
    {
        if (!Directory.Exists(Folder))
            return;
        var oldest = DateOnly.FromDateTime(nowUtc.UtcDateTime).AddDays(-retentionDays);
        foreach (var file in Directory.EnumerateFiles(Folder, "*.bin"))
        {
            if (DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day) && day < oldest)
            {
                try { File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private string PathFor(DateOnly day) => Path.Combine(Folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".bin");

    /// <summary>Lee los nombres del archivo de un día y recorta un final roto. Devuelve los números ya usados.</summary>
    private static Dictionary<string, ushort> Repair(string path)
    {
        var ids = new Dictionary<string, ushort>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return ids;
        // Si el archivo está ocupado (un antivirus, una copia de seguridad) se deja para el minuto siguiente: no está roto.
        long valid = ReadFile(path, (_, _) => { }, ids, throwIfBusy: true);
        if (valid < Magic.Length)
        {
            File.Delete(path); // no es un archivo nuestro o está vacío: se empieza de nuevo
            ids.Clear();
            return ids;
        }
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
        if (file.Length > valid)
            file.SetLength(valid);
        return ids;
    }

    /// <summary>Recorre los minutos de un archivo. Devuelve hasta dónde es válido.</summary>
    private static long ReadFile(string path, Action<long, Dictionary<string, MinuteValue>> onMinute,
        Dictionary<string, ushort>? idsOut = null, bool throwIfBusy = false)
    {
        var names = new Dictionary<ushort, string>();
        long valid = 0;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic))
                return 0;
            valid = stream.Position;
            var values = new Dictionary<string, MinuteValue>(StringComparer.Ordinal);
            while (stream.Position < stream.Length)
            {
                byte type = reader.ReadByte();
                if (type == IdRecord)
                {
                    ushort index = reader.ReadUInt16();
                    string id = reader.ReadString();
                    names[index] = id;
                    idsOut?.TryAdd(id, index);
                }
                else if (type == MinuteRecordType)
                {
                    long minute = reader.ReadInt64();
                    int count = reader.ReadUInt16();
                    values.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        ushort index = reader.ReadUInt16();
                        float avg = reader.ReadSingle();
                        float max = reader.ReadSingle();
                        if (names.TryGetValue(index, out var id))
                            values[id] = new MinuteValue(avg, max);
                    }
                    onMinute(minute, values);
                }
                else
                {
                    break; // datos rotos: lo anterior vale
                }
                valid = stream.Position;
            }
        }
        catch (EndOfStreamException)
        {
            // Registro cortado: se queda lo anterior.
        }
        catch (Exception ex) when (!throwIfBusy && ex is (IOException or UnauthorizedAccessException))
        {
            // Al consultar, un día que no se puede leer se queda en blanco.
        }
        return valid;
    }
}

/// <summary>D2: el historial en un CSV que abre Excel (separador y decimales del idioma del equipo).</summary>
public static class HistoryCsv
{
    public static string Build(SensorHistory history, IReadOnlyList<string> names, CultureInfo culture, TimeZoneInfo zone)
    {
        string sep = culture.TextInfo.ListSeparator;
        string Cell(string text) =>
            text.Contains(sep, StringComparison.Ordinal) || text.Contains('"') || text.Contains('\n')
                ? "\"" + text.Replace("\"", "\"\"") + "\""
                : text;
        string Number(float? value) => value is { } v ? Math.Round(v, 2).ToString("0.##", culture) : "";

        var sb = new StringBuilder();
        var header = new List<string> { "Fecha y hora" };
        for (int i = 0; i < history.Series.Length; i++)
        {
            string name = i < names.Count ? names[i] : history.Series[i].SensorId;
            header.Add(Cell(name));
            if (history.Series[i].Max is not null)
                header.Add(Cell(name + " máx."));
        }
        sb.Append(string.Join(sep, header)).Append("\r\n");

        int points = history.Series.Length == 0 ? 0 : history.Series.Max(s => s.Values.Length);
        string format = history.IntervalMs >= 60_000 ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd HH:mm:ss";
        var start = history.EndUtc.AddMilliseconds(-(double)points * history.IntervalMs);
        for (int p = 0; p < points; p++)
        {
            var at = TimeZoneInfo.ConvertTime(start.AddMilliseconds((double)p * history.IntervalMs), zone);
            var row = new List<string> { at.ToString(format, CultureInfo.InvariantCulture) };
            foreach (var series in history.Series)
            {
                row.Add(Number(p < series.Values.Length ? series.Values[p] : null));
                if (series.Max is { } max)
                    row.Add(Number(p < max.Length ? max[p] : null));
            }
            sb.Append(string.Join(sep, row)).Append("\r\n");
        }
        return sb.ToString();
    }
}

/// <summary>«Hace 5 min 03 s», «Hace 2 h 10 min», «Hace 3 d 4 h», para el ratón sobre la gráfica.</summary>
public static class TimeAgo
{
    public static string Text(int seconds) => seconds switch
    {
        <= 0 => "Ahora",
        < 60 => $"Hace {seconds} s",
        < 3600 => $"Hace {seconds / 60} min {seconds % 60:00} s",
        < 86400 => $"Hace {seconds / 3600} h {seconds % 3600 / 60:00} min",
        _ => $"Hace {seconds / 86400} d {seconds % 86400 / 3600} h",
    };
}
