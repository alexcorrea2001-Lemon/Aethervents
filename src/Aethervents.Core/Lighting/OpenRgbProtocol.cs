using System.Buffers.Binary;
using System.Text;

namespace Aethervents.Core.Lighting;

/// <summary>Un modo de un dispositivo de OpenRGB (solo lo que usa Aethervents).</summary>
public sealed record OpenRgbMode(string Name, int Value, uint Flags);

/// <summary>Una zona de un dispositivo de OpenRGB.</summary>
public sealed record OpenRgbZone(string Name, int Type, uint LedCount);

/// <summary>Un dispositivo (controlador) de OpenRGB.</summary>
public sealed record OpenRgbDevice(
    int Index,
    int Type,
    string Name,
    string Vendor,
    string Description,
    string Location,
    string Serial,
    int ActiveMode,
    OpenRgbMode[] Modes,
    OpenRgbZone[] Zones,
    int LedCount)
{
    /// <summary>Clave estable entre reinicios: nombre y ubicación (el índice puede cambiar).</summary>
    public string Key => $"{Name}|{Location}";

    /// <summary>Tiene un modo «Direct» (o equivalente) para recibir colores desde fuera.</summary>
    public bool HasDirectMode => Modes.Any(m => m.Name.Equals("Direct", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Protocolo del servidor SDK de OpenRGB (TCP, puerto 6742): construcción y lectura de paquetes.
/// Todos los enteros son little-endian. Cada paquete empieza por una cabecera de 16 bytes:
/// «ORGB», índice del dispositivo, identificador del paquete y tamaño de los datos.
/// </summary>
/// <remarks>Lógica pura, sin red, para poder probarla. El cliente TCP está en el servicio.</remarks>
public static class OpenRgbProtocol
{
    public const int HeaderSize = 16;

    /// <summary>Versión más alta del protocolo que entiende Aethervents.</summary>
    /// <remarks>La 4 corresponde a OpenRGB 0.9. Con un servidor más nuevo se negocia la 4.</remarks>
    public const uint ClientVersion = 4;

    /// <summary>Tamaño máximo aceptado de un paquete (un controlador con muchos LED ocupa unos pocos KB).</summary>
    public const int MaxPacketSize = 4 * 1024 * 1024;

    public const uint RequestControllerCount = 0;
    public const uint RequestControllerData = 1;
    public const uint RequestProtocolVersion = 40;
    public const uint SetClientName = 50;
    public const uint DeviceListUpdated = 100;
    public const uint UpdateLeds = 1050;
    public const uint UpdateZoneLeds = 1051;
    public const uint SetCustomMode = 1100;
    public const uint UpdateMode = 1101;

    private static ReadOnlySpan<byte> Magic => "ORGB"u8;

    public static byte[] Packet(uint deviceIndex, uint packetId, ReadOnlySpan<byte> payload = default)
    {
        var buffer = new byte[HeaderSize + payload.Length];
        Magic.CopyTo(buffer);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), deviceIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(8), packetId);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(12), (uint)payload.Length);
        payload.CopyTo(buffer.AsSpan(HeaderSize));
        return buffer;
    }

    /// <summary>Lee una cabecera. Lanza <see cref="FormatException"/> si no es de OpenRGB.</summary>
    public static (uint DeviceIndex, uint PacketId, int Size) ReadHeader(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderSize || !header[..4].SequenceEqual(Magic))
            throw new FormatException("Paquete de OpenRGB no válido.");
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        if (size > MaxPacketSize)
            throw new FormatException("Paquete de OpenRGB demasiado grande.");
        return (BinaryPrimitives.ReadUInt32LittleEndian(header[4..]), BinaryPrimitives.ReadUInt32LittleEndian(header[8..]), (int)size);
    }

    public static byte[] ProtocolVersionRequest(uint version = ClientVersion) =>
        Packet(0, RequestProtocolVersion, UInt32(version));

    public static byte[] ClientNameRequest(string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        return Packet(0, SetClientName, bytes);
    }

    public static byte[] ControllerCountRequest() => Packet(0, RequestControllerCount);

    public static byte[] ControllerDataRequest(uint index, uint version) =>
        version == 0 ? Packet(index, RequestControllerData) : Packet(index, RequestControllerData, UInt32(version));

    public static byte[] CustomModeRequest(uint index) => Packet(index, SetCustomMode);

    /// <summary>Colores de todos los LED de un dispositivo, en orden.</summary>
    public static byte[] UpdateLedsRequest(uint index, IReadOnlyList<RgbColor> colors)
    {
        int size = 4 + 2 + 4 * colors.Count;
        var payload = new byte[size];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)size); // el tamaño se cuenta a sí mismo
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), (ushort)colors.Count);
        for (int i = 0; i < colors.Count; i++)
        {
            int o = 6 + 4 * i;
            payload[o] = colors[i].R;
            payload[o + 1] = colors[i].G;
            payload[o + 2] = colors[i].B;
            // payload[o + 3]: relleno, a cero
        }
        return Packet(index, UpdateLeds, payload);
    }

    /// <summary>Un mismo color para todos los LED.</summary>
    public static byte[] UpdateLedsRequest(uint index, int ledCount, RgbColor color) =>
        UpdateLedsRequest(index, Enumerable.Repeat(color, Math.Max(0, ledCount)).ToArray());

    public static uint ReadUInt32(ReadOnlySpan<byte> payload) =>
        payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(payload) : 0;

    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>Lee los datos de un controlador (respuesta a REQUEST_CONTROLLER_DATA) con la versión negociada.</summary>
    public static OpenRgbDevice ParseController(int index, ReadOnlySpan<byte> data, uint version)
    {
        var r = new Reader(data);
        r.UInt32(); // data_size
        int type = r.Int32();
        string name = r.String();
        string vendor = version >= 1 ? r.String() : "";
        string description = r.String();
        r.String(); // versión del firmware
        string serial = r.String();
        string location = r.String();

        int modeCount = r.UInt16();
        int activeMode = r.Int32();
        var modes = new OpenRgbMode[modeCount];
        for (int i = 0; i < modeCount; i++)
        {
            string modeName = r.String();
            int value = r.Int32();
            uint flags = r.UInt32();
            r.Skip(8); // speed_min, speed_max
            if (version >= 3)
                r.Skip(8); // brightness_min, brightness_max
            r.Skip(8); // colors_min, colors_max
            r.Skip(4); // speed
            if (version >= 3)
                r.Skip(4); // brightness
            r.Skip(8); // direction, color_mode
            r.Skip(4 * r.UInt16()); // colores del modo
            modes[i] = new OpenRgbMode(modeName, value, flags);
        }

        int zoneCount = r.UInt16();
        var zones = new OpenRgbZone[zoneCount];
        for (int i = 0; i < zoneCount; i++)
        {
            string zoneName = r.String();
            int zoneType = r.Int32();
            r.Skip(8); // leds_min, leds_max
            uint ledCount = r.UInt32();
            int matrixLength = r.UInt16();
            if (matrixLength > 0)
                r.Skip(matrixLength); // alto, ancho y mapa (matrix_len ya los incluye)
            if (version >= 4)
            {
                int segments = r.UInt16();
                for (int s = 0; s < segments; s++)
                {
                    r.String();
                    r.Skip(12); // tipo, inicio, número de LED
                }
            }
            zones[i] = new OpenRgbZone(zoneName, zoneType, ledCount);
        }

        int leds = r.UInt16();
        for (int i = 0; i < leds; i++)
        {
            r.String();
            r.Skip(4); // value
        }

        return new OpenRgbDevice(index, type, name, vendor, description, location, serial, activeMode, modes, zones, leds);
    }

    /// <summary>Nombre en español del tipo de dispositivo de OpenRGB.</summary>
    public static string TypeName(int type) => type switch
    {
        0 => "Placa base",
        1 => "Memoria RAM",
        2 => "Tarjeta gráfica",
        3 => "Refrigeración",
        4 => "Tira de LED",
        5 => "Teclado",
        6 => "Ratón",
        7 => "Alfombrilla",
        8 => "Auriculares",
        9 => "Soporte de auriculares",
        10 => "Mando",
        11 => "Luz",
        12 => "Altavoz",
        13 => "Virtual",
        14 => "Almacenamiento",
        15 => "Caja",
        16 => "Micrófono",
        17 => "Accesorio",
        18 => "Teclado numérico",
        _ => "Otro",
    };

    /// <summary>Probado en el equipo de referencia: placa base y tarjeta gráfica.</summary>
    public static bool IsSupportedType(int type) => type is 0 or 2;

    /// <summary>La memoria RAM queda fuera de la v1.0 (riesgo en el bus SMBus): se deja sin tocar por defecto.</summary>
    public static bool IsOffByDefault(int type) => type == 1;

    /// <summary>Lector secuencial little-endian que falla con <see cref="FormatException"/> si los datos se acaban.</summary>
    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _pos;

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || _pos + count > _data.Length)
                throw new FormatException("Datos de OpenRGB incompletos.");
            var span = _data.Slice(_pos, count);
            _pos += count;
            return span;
        }

        public void Skip(int count) => Take(count);
        public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

        /// <summary>Longitud (u16, con el nulo final) y los caracteres.</summary>
        public string String()
        {
            int length = UInt16();
            var bytes = Take(length);
            if (bytes.Length > 0 && bytes[^1] == 0)
                bytes = bytes[..^1];
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
