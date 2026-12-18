using Aethervents.Core.Diagnostics;

namespace Aethervents.Core.Tests;

/// <summary>D3: lista «Actividad» con lo que ha hecho el servicio.</summary>
public class ActivityLogTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Lo_mas_nuevo_va_primero()
    {
        var log = new ActivityLog();
        log.Add("Uno", T0);
        log.Add("Dos", T0.AddMinutes(1));

        Assert.Equal(["Dos", "Uno"], log.Entries.Select(e => e.Text).ToArray());
    }

    [Fact]
    public void Lo_mismo_seguido_no_se_repite_durante_10_minutos()
    {
        var log = new ActivityLog();

        Assert.True(log.Add("Mucho calor", T0));
        Assert.False(log.Add("Mucho calor", T0.AddMinutes(5)));
        Assert.True(log.Add("Mucho calor", T0.AddMinutes(11)));
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void Se_guardan_como_mucho_100()
    {
        var log = new ActivityLog();
        for (int i = 0; i < 150; i++)
            log.Add($"Suceso {i}", T0.AddMinutes(i));

        Assert.Equal(ActivityLog.Max, log.Entries.Count);
        Assert.Equal("Suceso 149", log.Entries[0].Text);
    }

    [Fact]
    public void El_diagnostico_incluye_la_actividad_reciente()
    {
        var log = new ActivityLog();
        log.Add("«Fan #6» se reconoce como bomba y queda protegido.", T0);

        string text = DiagnosticReport.Build(new DiagnosticInput("1.3.0", "Windows", null, null, null, null, null, null, log));

        Assert.Contains("Actividad reciente", text);
        Assert.Contains("2026-12-18 10:00 UTC  «Fan #6» se reconoce como bomba y queda protegido.", text);
    }
}
