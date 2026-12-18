using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Sensors;
using Aethervents.UI.Controls;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

// Monitorización: columnas del Resumen, líneas de las filas y textos por tipo de componente.
public sealed partial class MonitoringViewModel
{
    /// <summary>
    /// Columnas del Resumen: CPU y gráficas una por una; placa base con su chip de sensores; memoria y discos juntos
    /// (un apartado por componente).
    /// </summary>
    private void BuildSummary(SensorSnapshot snapshot)
    {
        SummaryColumn? board = null, storage = null;
        var columns = new List<SummaryColumn>();
        foreach (var group in Groups)
        {
            switch (group.Kind)
            {
                case HardwareKind.Cpu:
                case HardwareKind.Gpu:
                    columns.Add(new SummaryColumn(group.KindText, group.Name, group, [group], BySection: true));
                    break;
                case HardwareKind.Memory:
                case HardwareKind.Storage:
                    storage ??= new SummaryColumn("Memoria y discos", "", group, [], BySection: false);
                    storage.Groups.Add(group);
                    break;
                default:
                    board ??= new SummaryColumn("Placa base", group.Name, group, [], BySection: true);
                    board.Groups.Add(group);
                    break;
            }
        }
        if (board is not null)
            columns.Add(board);
        if (storage is not null)
            columns.Add(storage);

        foreach (var col in columns)
        {
            string model = col.Model;
            if (string.IsNullOrEmpty(model))
            {
                int memory = col.Groups.Count(g => g.Kind == HardwareKind.Memory) > 0 ? 1 : 0;
                int drives = col.Groups.Count(g => g.Kind == HardwareKind.Storage);
                model = drives == 1 ? "1 disco" : $"{drives} discos";
                _ = memory;
            }
            var vm = new SummaryColumnViewModel(col.Title, model, col.Detail);
            if (col.BySection)
            {
                foreach (var byKind in col.Groups.SelectMany(g => g.Rows).GroupBy(r => r.Kind).OrderBy(g => g.Key))
                {
                    var section = new SensorSectionViewModel(SectionTitle(byKind.Key));
                    section.Rows.AddRange(byKind);
                    vm.Sections.Add(section);
                }
            }
            else
            {
                foreach (var g in col.Groups)
                {
                    var section = new SensorSectionViewModel(g.Name.ToUpperInvariant());
                    section.Rows.AddRange(g.Rows);
                    vm.Sections.Add(section);
                }
            }
            SummaryColumns.Add(vm);
        }
        OnPropertyChanged(nameof(SummaryColumnCount));
    }

    private sealed record SummaryColumn(string Title, string Model, HardwareGroupViewModel? Detail,
        List<HardwareGroupViewModel> Groups, bool BySection);

    /// <summary>Media y línea de 10 minutos de los sensores visibles del componente abierto en el Detalle.</summary>
    private async Task RefreshRowHistoryAsync()
    {
        if (ShowSummary || SelectedGroup is not { } group)
            return;
        var rows = group.Rows.Where(r => r.IsVisible).Take(48).ToArray();
        foreach (var chunk in rows.Chunk(SensorHistoryBuffer.MaxSensorsPerRequest))
        {
            var history = await SensorClient.GetHistoryAsync(chunk.Select(r => r.Id).ToArray(), 600);
            if (history is null)
                return;
            foreach (var row in chunk)
                row.SetHistory(history.Series.FirstOrDefault(x => x.SensorId == row.Id)?.Values);
        }
    }

    private static string SectionTitle(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => "TEMPERATURAS",
        SensorKind.Load => "USO",
        SensorKind.Clock => "RELOJ",
        SensorKind.Power => "POTENCIA",
        SensorKind.Voltage => "VOLTAJES",
        SensorKind.Fan => "VENTILADORES",
        SensorKind.Control => "CONTROL DE VENTILADORES",
        SensorKind.Data => "DATOS",
        _ => "OTROS",
    };

    private static string KindText(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => "Procesador",
        HardwareKind.Gpu => "Tarjeta gráfica",
        HardwareKind.Memory => "Memoria",
        HardwareKind.Motherboard => "Placa base",
        HardwareKind.SuperIo => "Chip de sensores de la placa",
        HardwareKind.Storage => "Almacenamiento",
        HardwareKind.Cooler => "Refrigeración líquida",
        _ => "Otro",
    };

    private static string Glyph(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => "",
        HardwareKind.Gpu => "",
        HardwareKind.Memory => "",
        HardwareKind.Motherboard or HardwareKind.SuperIo => "",
        HardwareKind.Storage => "",
        _ => "",
    };
}
