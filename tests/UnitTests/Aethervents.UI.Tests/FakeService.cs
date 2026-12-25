using System.Text.Json;
using Aethervents.Core.Fans;
using Aethervents.Core.Ipc;
using Aethervents.Core.Json;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;

namespace Aethervents.UI.Tests;

/// <summary>Un servicio de mentira con un PC parecido al de José Alejandro: las pantallas salen llenas, como de verdad.</summary>
public sealed class FakeService : IDisposable
{
    public const string Board = "ASUS TUF GAMING B660-PLUS WIFI D4", Card = "Gigabyte GeForce RTX 3070 Eagle OC";

    public FakeService() => IpcClient.Fake = Answer;

    public void Dispose() => IpcClient.Fake = null;

    private static readonly FanCurveDef Low = new("u-baja", "Baja", FanTempSource.Cpu, [new(30, 22), new(55, 30), new(75, 55), new(90, 90)]);
    private static readonly FanCurveDef High = new("u-alta", "Alta", FanTempSource.Gpu, [new(30, 35), new(50, 50), new(70, 80), new(85, 100)]);
    private static readonly FanCurveDef Mix = new("u-mezcla", "Mezcla", FanTempSource.Auto, [new(30, 30), new(80, 100)], MixIds: ["u-baja", "u-alta"]);

    public static FanStatus Fans { get; } = new(true, null, false, false,
    [
        new("c1", "f1", "Fan #1", FanMode.Curve, 60, 24, 690, Target: 24, EverSpun: true, ChipId: "/lpc", CurveId: "u-baja"),
        new("c2", "f2", "Fan #2", FanMode.Curve, 60, 24, 676, Target: 24, EverSpun: true, GroupLeader: "c1", ChipId: "/lpc", CurveId: "u-baja"),
        new("c3", "f3", "Fan #3", FanMode.Manual, 60, 60, 1240, Target: 60, EverSpun: true, ChipId: "/lpc"),
        new("c4", "f4", "Fan #4", FanMode.Bios, 60, 26, 4066, LockReason: "Es una bomba.", EverSpun: true, ChipId: "/lpc"),
        new("c5", "f5", "Fan #5", FanMode.Auto, 60, 30, 0, ChipId: "/lpc"),
        new("g1", "gf1", "GPU Fan 1", FanMode.Auto, 60, 42, 1310, Target: 42, IsGpu: true, EverSpun: true, ChipId: "/gpu"),
    ], "silent", [.. FanCurves.BuiltIns, Low, High, Mix], CpuTemperature: 48, GpuTemperature: 62);

    public static SensorSnapshot Sensors => new(DateTimeOffset.UtcNow, 2000,
    [
        new("/cpu", "12th Gen Intel Core i5-12600KF", HardwareKind.Cpu), new("/gpu", "NVIDIA GeForce RTX 3070", HardwareKind.Gpu),
        new("/ram", "Total Memory", HardwareKind.Memory), new("/mb", Board, HardwareKind.Motherboard),
        new("/lpc", "Nuvoton NCT6798D", HardwareKind.SuperIo, 3), new("/ssd", "Samsung SSD 980 PRO 1TB", HardwareKind.Storage),
    ],
    [
        new("/cpu/t", 0, "CPU Package", SensorKind.Temperature, 48, 31, 79), new("/cpu/l", 0, "CPU Total", SensorKind.Load, 23, 1, 100),
        new("/cpu/c", 0, "P-Core #1", SensorKind.Clock, 4890, 800, 4900), new("/cpu/p", 0, "CPU Package", SensorKind.Power, 41, 8, 144),
        new("/gpu/t", 1, "GPU Core", SensorKind.Temperature, 82, 34, 84), new("/gpu/l", 1, "GPU Core", SensorKind.Load, 97, 0, 100),
        new("/gpu/c", 1, "GPU Core", SensorKind.Clock, 1905, 210, 1980), new("/gpu/p", 1, "GPU Package", SensorKind.Power, 214, 18, 226),
        new("gf1", 1, "GPU Fan 1", SensorKind.Fan, 1310, 0, 1700),
        new("/ram/l", 2, "Memory", SensorKind.Load, 58, 40, 71), new("/ram/u", 2, "Memory Used", SensorKind.Data, 18.4f), new("/ram/a", 2, "Memory Available", SensorKind.Data, 13.4f),
        new("f1", 4, "Fan #1", SensorKind.Fan, 690, 650, 1700), new("f2", 4, "Fan #2", SensorKind.Fan, 676, 640, 1690),
        new("f3", 4, "Fan #3", SensorKind.Fan, 1240, 600, 1500), new("f4", 4, "Fan #4", SensorKind.Fan, 4066, 3990, 4110),
        new("f5", 4, "Fan #5", SensorKind.Fan, 0, 0, 0), new("/lpc/t", 4, "Temperature #1", SensorKind.Temperature, 37, 30, 41),
        new("/lpc/v", 4, "Vcore", SensorKind.Voltage, 1.192f, 0.7f, 1.32f),
        new("/ssd/t", 5, "Temperature", SensorKind.Temperature, 44, 33, 58), new("/ssd/u", 5, "Used Space", SensorKind.Load, 63),
    ]);

    /// <summary>Cómo están las luces; cada prueba puede cambiar el ajuste de la placa.</summary>
    public LightingEffect BoardEffect { get; set; } = new() { Mode = LightingMode.Temperature };

    private LightingStatus Lights()
    {
        var settings = new LightingSettings { Enabled = true };
        settings.Custom["placa"] = BoardEffect;
        settings.SaveLedProfile("placa", "Navidad", new() { [0] = "#EF4444", [1] = "#22C55E", [2] = "#EF4444", [3] = "#22C55E" });
        return new(true, null,
        [
            new("placa", Board, "Placa base", 2, 6, true, true, true, BoardEffect.Mode, "#22C55E", ["Rainbow", "Color Cycle"],
                [new("Aura Mainboard", 4, "#22C55E"), new("Aura Addressable 1", 2, "#8B5CF6", true)],
                ["Naranja", "Azul", "Verde", "Rojo", "Tira 1", "Tira 2"]),
            new("grafica", Card, "Tarjeta gráfica", 1, 1, true, true, false, LightingMode.Static, "#8B5CF6", ["Wave"]),
            new("ram", "Corsair Vengeance RGB", "Memoria RAM", 1, 10, false, false),
        ], settings, "#22C55E", 62, "OpenRGB 1.1", 48, 62, ["Trabajo"]);
    }

    private IpcResponse Answer(string type, JsonElement? payload) => type switch
    {
        IpcMessageTypes.SensorsGet => Ok(IpcPayload.From(Sensors, AetherventsJson.Default.SensorSnapshot)),
        IpcMessageTypes.SensorsHistory => Ok(IpcPayload.From(History(IpcPayload.Read(payload, AetherventsJson.Default.SensorHistoryRequest)!), AetherventsJson.Default.SensorHistory)),
        IpcMessageTypes.FansStatus => Ok(IpcPayload.From(Fans, AetherventsJson.Default.FanStatus)),
        IpcMessageTypes.LightingStatus or IpcMessageTypes.LightingSet or IpcMessageTypes.LightingRescan =>
            Ok(IpcPayload.From(Lights(), AetherventsJson.Default.LightingStatus)),
        _ => new IpcResponse(1, false, "La prueba no contesta a «" + type + "»."),
    };

    private static IpcResponse Ok(JsonElement? payload) => new(1, true, null, payload);

    private static SensorHistory History(SensorHistoryRequest request)
    {
        var now = Sensors.Sensors.ToDictionary(s => s.Id, s => s.Value ?? 0);
        return new(DateTimeOffset.UtcNow, request.Seconds * 1000 / 60, [.. request.SensorIds.Select((id, k) => new SensorSeries(id,
            [.. Enumerable.Range(0, 60).Select(i => (float?)(now.GetValueOrDefault(id) * (0.9f + 0.1f * MathF.Sin(i / 6f + k))))]))]);
    }
}
