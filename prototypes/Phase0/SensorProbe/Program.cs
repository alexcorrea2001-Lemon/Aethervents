// SensorProbe: prototipo de la Fase 0 de Aethervents.
// Uso:
//   SensorProbe sensores              Lista todo el hardware y sus sensores (puntos 2 y 3).
//   SensorProbe ram [minutos] [minimo] [recortar]
//                                     Mide la memoria con lectura cada 1 s (punto 1). Por defecto 10 min.
//                                     minimo: solo CPU, GPU y placa. recortar: libera al final del
//                                     minuto 1 las páginas que solo se usaron al arrancar.
//   SensorProbe ventilador            Lista los canales de ventilador controlables de la placa.
//   SensorProbe ventilador N P [s]    Pone el canal N al P % durante s segundos (15 por defecto)
//                                     y devuelve el control a la BIOS al terminar (punto 3).
// Cada orden guarda un informe .txt junto al ejecutable.

using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.Hardware;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

var report = new Report();
report.Line($"Aethervents SensorProbe · {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
report.Line($"Windows: {Environment.OSVersion.VersionString} · .NET {Environment.Version}");
report.Line($"Administrador: {(IsAdmin() ? "sí" : "NO (el acceso a la placa base no funcionará)")}");
report.Line("");

string command = args.Length > 0 ? args[0].ToLowerInvariant() : "ayuda";
int exit = command switch
{
    "sensores" => Sensors(report),
    "ram" => Ram(report, args.Length > 1 ? int.Parse(args[1]) : 10,
                 args.Skip(2).Any(a => a.Equals("minimo", StringComparison.OrdinalIgnoreCase)),
                 args.Skip(2).Any(a => a.Equals("recortar", StringComparison.OrdinalIgnoreCase))),
    "ventilador" => Fan(report, args),
    _ => Help(),
};

if (command is "sensores" or "ram" or "ventilador")
{
    string file = Path.Combine(AppContext.BaseDirectory, $"fase0-{command}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
    File.WriteAllText(file, report.ToString(), Encoding.UTF8);
    Console.WriteLine();
    Console.WriteLine($"Informe guardado en: {file}");
}
return exit;

// ---------------------------------------------------------------------------

static int Help()
{
    Console.WriteLine("""
        Órdenes:
          SensorProbe sensores
          SensorProbe ram [minutos]
          SensorProbe ventilador
          SensorProbe ventilador <canal> <porcentaje> [segundos]
        """);
    return 1;
}

static Computer OpenComputer()
{
    var computer = new Computer
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsMotherboardEnabled = true,
        IsControllerEnabled = true,
        IsStorageEnabled = true,
    };
    computer.Open();
    return computer;
}

static void UpdateAll(IComputer computer)
{
    foreach (var hw in computer.Hardware)
    {
        hw.Update();
        foreach (var sub in hw.SubHardware) sub.Update();
    }
}

static IEnumerable<IHardware> AllHardware(IComputer computer) =>
    computer.Hardware.SelectMany(h => new[] { h }.Concat(h.SubHardware));

// Puntos 2 y 3: inventario de sensores y chip Super I/O ------------------------

static int Sensors(Report r)
{
    var computer = OpenComputer();
    try
    {
        UpdateAll(computer);
        Thread.Sleep(1500);   // algunas lecturas (carga de CPU) necesitan dos muestras
        UpdateAll(computer);

        var superIo = AllHardware(computer).Where(h => h.HardwareType == HardwareType.SuperIO).ToList();
        r.Line("== Resumen ==");
        r.Line(superIo.Count > 0
            ? $"Chip Super I/O detectado: {string.Join(", ", superIo.Select(h => h.Name))}"
            : "Chip Super I/O: NO detectado. Comprueba que PawnIO está instalado y que se ejecuta como administrador.");
        r.Line("");

        foreach (var hw in computer.Hardware)
            Dump(r, hw, 0);

        int zeros = AllHardware(computer).SelectMany(h => h.Sensors)
            .Count(s => s.SensorType is SensorType.Temperature or SensorType.Fan && s.Value is 0);
        r.Line("");
        r.Line($"Temperaturas o ventiladores que leen 0: {zeros} (un ventilador desconectado lee 0 con normalidad).");
    }
    finally { computer.Close(); }
    return 0;
}

static void Dump(Report r, IHardware hw, int depth)
{
    string pad = new(' ', depth * 2);
    r.Line($"{pad}[{hw.HardwareType}] {hw.Name}");
    foreach (var s in hw.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
    {
        string value = s.Value.HasValue ? $"{s.Value.Value:0.##} {Unit(s.SensorType)}" : "sin lectura";
        string ctrl = s.Control is null ? "" : "  [controlable]";
        r.Line($"{pad}  {s.SensorType,-12} #{s.Index,-2} {s.Name,-28} {value}{ctrl}");
    }
    foreach (var sub in hw.SubHardware) Dump(r, sub, depth + 1);
}

static string Unit(SensorType t) => t switch
{
    SensorType.Temperature => "°C",
    SensorType.Fan => "RPM",
    SensorType.Control or SensorType.Load or SensorType.Level => "%",
    SensorType.Clock => "MHz",
    SensorType.Voltage => "V",
    SensorType.Power => "W",
    SensorType.Data => "GB",
    SensorType.SmallData => "MB",
    _ => "",
};

// Punto 1: memoria con la definición de la especificación --------------------

static int Ram(Report r, int minutes, bool minimal, bool trim)
{
    r.Line($"Medición de memoria: lectura de sensores cada 1 s durante {minutes} min, sin interfaz.");
    r.Line(minimal
        ? "Modo mínimo: solo CPU, GPU y placa base (lo que necesita el control de ventiladores)."
        : "Modo completo: CPU, GPU, placa, memoria, controladores y discos.");
    r.Line(trim ? "Recorte: se liberan una vez las páginas de arranque al final del minuto 1." : "Recorte: no.");
    r.Line($"Compilación: {(System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "sin JIT")} · " +
           $"GC concurrente: {(AppContext.TryGetSwitch("System.GC.Concurrent", out bool conc) ? (conc ? "sí" : "no") : "sí (por defecto)")} · " +
           $"variante: {(AppContext.GetData("Aethervents.Variant") as string ?? "normal")}");
    r.Line("Métrica principal: Private Working Set (columna «Memoria» del Administrador de tareas).");
    r.Line("");

    using var proc = Process.GetCurrentProcess();
    using var privateWs = new PerformanceCounter("Process", "Working Set - Private", proc.ProcessName, readOnly: true);
    var computer = minimal
        ? new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true }
        : OpenComputer();
    if (minimal) computer.Open();
    var samples = new List<double>();
    var updateMs = new List<double>();
    try
    {
        // Reloj real: la lectura de sensores tarda, así que se programa cada tick sobre el tiempo transcurrido.
        var clock = Stopwatch.StartNew();
        var total = TimeSpan.FromMinutes(minutes);
        long tick = 0;
        int nextMinute = 1;
        while (clock.Elapsed < total)
        {
            var t0 = clock.Elapsed;
            UpdateAll(computer);
            updateMs.Add((clock.Elapsed - t0).TotalMilliseconds);
            tick++;
            var wait = TimeSpan.FromSeconds(tick) - clock.Elapsed;
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);

            if (clock.Elapsed >= TimeSpan.FromMinutes(nextMinute))
            {
                proc.Refresh();
                double pws = privateWs.NextValue() / 1048576.0;
                samples.Add(pws);
                r.Line($"min {nextMinute,3}: Private WS {pws,6:0.0} MB · Working Set {proc.WorkingSet64 / 1048576.0,6:0.0} MB · " +
                       $"Private Bytes {proc.PrivateMemorySize64 / 1048576.0,6:0.0} MB · GC {GC.GetTotalMemory(false) / 1048576.0,5:0.0} MB");
                if (trim && nextMinute == 1)
                {
                    GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                    EmptyWorkingSet(proc.Handle);
                    r.Line("        (recorte aplicado)");
                }
                nextMinute++;
            }
        }
    }
    finally { computer.Close(); }

    if (updateMs.Count > 0)
    {
        var sorted = updateMs.Order().ToList();
        r.Line("");
        r.Line($"Duración de cada lectura de sensores: media {updateMs.Average():0} ms · p95 {sorted[(int)(sorted.Count * 0.95)]:0} ms · máx {sorted[^1]:0} ms");
    }

    if (samples.Count > 0)
    {
        r.Line("");
        r.Line($"Valor final (Private WS): {samples[^1]:0.0} MB · máximo {samples.Max():0.0} MB · objetivo < 50 MB");
        r.Line(samples[^1] < 50 ? "Resultado: DENTRO del objetivo." : "Resultado: FUERA del objetivo; se documenta el valor real.");
        r.Line("Nota: solo mide este proceso de prueba (sin servicio de Windows, IPC ni bandeja).");
    }
    return 0;
}

// Punto 3: prueba de un ventilador de la placa --------------------------------

static int Fan(Report r, string[] args)
{
    var computer = OpenComputer();
    try
    {
        UpdateAll(computer);
        var board = AllHardware(computer).Where(h => h.HardwareType == HardwareType.SuperIO).ToList();
        var controls = board.SelectMany(h => h.Sensors).Where(s => s.SensorType == SensorType.Control && s.Control is not null).ToList();
        var fans = board.SelectMany(h => h.Sensors).Where(s => s.SensorType == SensorType.Fan).ToList();

        if (board.Count == 0)
        {
            r.Line("No hay chip Super I/O accesible. Instala PawnIO y ejecuta como administrador.");
            return 2;
        }

        r.Line($"Chip: {string.Join(", ", board.Select(b => b.Name))}");
        r.Line("Canales controlables:");
        foreach (var c in controls)
            r.Line($"  canal {c.Index}: {c.Name,-22} ahora {c.Value:0}% · modo {c.Control!.ControlMode}");
        r.Line("Ventiladores:");
        foreach (var f in fans)
            r.Line($"  #{f.Index}: {f.Name,-22} {f.Value:0} RPM");

        if (args.Length < 3) return 0;

        int channel = int.Parse(args[1]);
        float percent = float.Parse(args[2]);
        int seconds = args.Length > 3 ? int.Parse(args[3]) : 15;

        // Límites del prototipo: nunca por debajo del 40 % ni más de 60 s.
        if (percent < 40 || percent > 100) { r.Line("El porcentaje debe estar entre 40 y 100."); return 1; }
        seconds = Math.Clamp(seconds, 5, 60);

        var target = controls.FirstOrDefault(c => c.Index == channel);
        if (target is null) { r.Line($"No existe el canal controlable {channel}."); return 1; }

        // Protección de bombas: un canal muy rápido, o al 100 % sin lectura de RPM, puede ser una bomba AIO.
        var rpm = fans.FirstOrDefault(f => f.Index == channel)?.Value ?? 0;
        if (rpm > 2500 || (target.Value >= 99 && rpm < 1))
        {
            r.Line($"Canal {channel} bloqueado: parece una bomba de refrigeración líquida ({rpm:0} RPM al {target.Value:0}%).");
            r.Line("El prototipo no prueba bombas.");
            return 1;
        }

        Console.WriteLine();
        Console.WriteLine($"Se pondrá «{target.Name}» al {percent:0}% durante {seconds} s y después se devolverá a la BIOS.");
        Console.Write("Escribe SI para continuar: ");
        if (Console.ReadLine()?.Trim().ToUpperInvariant() != "SI") { r.Line("Prueba cancelada por el usuario."); return 1; }

        var control = target.Control!;
        void Restore() { try { control.SetDefault(); } catch { /* se intenta siempre */ } }
        ConsoleCancelEventHandler onCancel = (_, e) => { Restore(); };
        Console.CancelKeyPress += onCancel;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Restore();

        r.Line("");
        r.Line($"Prueba: canal {channel} al {percent:0}% durante {seconds} s");
        try
        {
            control.SetSoftware(percent);
            for (int s = 1; s <= seconds; s++)
            {
                Thread.Sleep(1000);
                UpdateAll(computer);
                r.Line($"  t={s,2}s  control {target.Value:0}%  · " + string.Join("  ", fans.Select(f => $"#{f.Index} {f.Value:0} RPM")));
            }
        }
        finally
        {
            Restore();
            Console.CancelKeyPress -= onCancel;
        }

        Thread.Sleep(3000);
        UpdateAll(computer);
        r.Line($"Control devuelto a la BIOS. Modo actual: {control.ControlMode} · " +
               string.Join("  ", fans.Select(f => $"#{f.Index} {f.Value:0} RPM")));
    }
    finally { computer.Close(); }
    return 0;
}

[System.Runtime.InteropServices.DllImport("psapi.dll")]
static extern bool EmptyWorkingSet(IntPtr hProcess);

static bool IsAdmin()
{
    using var id = WindowsIdentity.GetCurrent();
    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
}

sealed class Report
{
    private readonly StringBuilder _sb = new();
    public void Line(string text) { Console.WriteLine(text); _sb.AppendLine(text); }
    public override string ToString() => _sb.ToString();
}
