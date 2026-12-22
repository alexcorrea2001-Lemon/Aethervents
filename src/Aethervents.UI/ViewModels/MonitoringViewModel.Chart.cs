using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

// Monitorización: la gráfica de los sensores elegidos, su historial y «Exportar».
public sealed partial class MonitoringViewModel
{
    private int _chartRequest;

    /// <param name="force">Si no, los rangos largos (del disco, por tramos de minutos) solo se piden cada 30 s.</param>
    private async Task RefreshChartAsync(bool force = true)
    {
        if (_selected.Count == 0)
        {
            _chartRequest++;
            ChartGroups = [];
            _chartHistory = null;
            return;
        }
        if (!force && _chartSeconds > 600 && DateTime.UtcNow - _lastChartFetch < TimeSpan.FromSeconds(30))
            return;
        _lastChartFetch = DateTime.UtcNow;

        int request = ++_chartRequest;
        var rows = _selected.ToArray();
        var history = await SensorClient.GetHistoryAsync(rows.Select(r => r.Id).ToArray(), _chartSeconds);
        // Si mientras tanto se ha elegido otra cosa u otro rango, esta respuesta ya no vale.
        if (history is null || request != _chartRequest)
            return;
        _chartHistory = history;
        _chartRows = rows;

        var drawn = rows
            .Select(r => (row: r, series: history.Series.FirstOrDefault(s => s.SensorId == r.Id)))
            .Where(x => x.series is not null && x.row.SeriesBrush is not null)
            .Select(x => (x.row.Kind, x.row, Series: new ChartSeries(x.series!.Values, x.row.SeriesBrush!, x.row.Name)))
            .ToArray();

        // Una gráfica por unidad: uso y control comparten el %, el resto va cada uno con su escala.
        var groups = drawn
            .GroupBy(d => ChartGroupKey(d.Kind))
            .OrderBy(g => g.Key)
            .ToArray();
        ChartGroups = groups
            .Select(g => new ChartGroup(ChartGroupTitle(g.First().Kind), ChartGroupUnit(g.First().Kind),
                g.Select(d => d.Series).ToArray(), g.Select(d => d.row).ToArray(), groups.Length == 1 ? 150 : 110, _chartSeconds))
            .ToArray();
    }

    private void ExportCsv()
    {
        if (_chartHistory is not { } history || history.Series.Length == 0)
            return;
        var names = history.Series
            .Select(s => _chartRows.FirstOrDefault(r => r.Id == s.SensorId) is { } r ? $"{r.Name} ({UnitName(r.Kind)})".Replace(" ()", "") : s.SensorId)
            .ToArray();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Aethervents {DateTime.Now:yyyy-MM-dd HH-mm}.csv",
            Filter = "Archivo CSV (Excel)|*.csv",
            DefaultExt = ".csv",
        };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            File.WriteAllText(dialog.FileName,
                HistoryCsv.Build(history, names, System.Globalization.CultureInfo.CurrentCulture, TimeZoneInfo.Local),
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("No se pudo guardar el archivo: " + ex.Message, "Exportar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string UnitName(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "°C",
        SensorKind.Fan => "RPM",
        SensorKind.Load or SensorKind.Control => "%",
        SensorKind.Clock => "MHz",
        SensorKind.Power => "W",
        SensorKind.Voltage => "V",
        SensorKind.Data => "GB",
        _ => "",
    };

    /// <summary>Orden y agrupación de las gráficas: mismas unidades juntas.</summary>
    private static int ChartGroupKey(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => 0,
        SensorKind.Fan => 1,
        SensorKind.Load or SensorKind.Control => 2,
        SensorKind.Clock => 3,
        SensorKind.Power => 4,
        SensorKind.Voltage => 5,
        SensorKind.Data => 6,
        _ => 7,
    };

    private static string ChartGroupTitle(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "Temperaturas (°C)",
        SensorKind.Fan => "Ventiladores (RPM)",
        SensorKind.Load or SensorKind.Control => "Uso y control (%)",
        SensorKind.Clock => "Relojes (MHz)",
        SensorKind.Power => "Potencia (W)",
        SensorKind.Voltage => "Voltajes (V)",
        SensorKind.Data => "Datos (GB)",
        _ => "Otros",
    };

    private static string ChartGroupUnit(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "°",
        SensorKind.Load or SensorKind.Control => "%",
        _ => "",
    };
}
