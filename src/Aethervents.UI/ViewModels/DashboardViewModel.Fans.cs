using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Aethervents.Core.Alerts;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;
using Aethervents.Core.Sensors;
using Aethervents.Core.Settings;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

// Inicio: cambio rápido de los ventiladores, lista de ventiladores, memoria y discos.
public sealed partial class DashboardViewModel
{
    // ---------- Cambio rápido de los ventiladores ----------

    /// <summary>BIOS y todas las curvas: cambian el modo general (lo que siguen los ventiladores en «Modo general»).</summary>
    public IReadOnlyList<CurveChoice> FanModes { get => _fanModes; private set => Set(ref _fanModes, value); }

    public string FanModeHint { get => _fanModeHint; private set => Set(ref _fanModeHint, value); }

    public bool HasFanModes => FanModes.Count > 0 && ShowFanQuickControl;

    private void UpdateFanModes()
    {
        if (_fanStatus is not { Available: true } status)
        {
            if (FanModes.Count > 0)
            {
                FanModes = [];
                _curvesKey = "";
                OnPropertyChanged(nameof(HasFanModes));
            }
            return;
        }

        var curves = status.Curves ?? [];
        string key = string.Join('|', curves.Select(c => c.Id + ":" + c.Name));
        if (key != _curvesKey)
        {
            _curvesKey = key;
            _updatingActive = true;
            FanModes = curves
                .Select(c => new CurveChoice(c.Name, c.Id, FanCurves.ShortLabel(c), c.IsMix ? null : c.Points, OnFanModeChosen))
                .Prepend(new CurveChoice("BIOS", null, FanCurves.ShortLabel(null), null, OnFanModeChosen))
                .ToArray();
            _activeKey = "\0"; // fuerza a marcar la elegida
            _updatingActive = false;
        }

        // Lo que diga el servicio, salvo justo después de un clic.
        if (DateTime.UtcNow - _lastActiveEdit >= ActiveEditHold && status.ActiveCurveId != _activeKey)
        {
            _activeKey = status.ActiveCurveId;
            _updatingActive = true;
            foreach (var option in FanModes)
                option.IsChecked = option.Value == status.ActiveCurveId;
            _updatingActive = false;
        }

        int followers = FanSlots.Followers(status.Channels);
        FanModeHint = followers switch
        {
            0 => "Ningún ventilador sigue el modo general: elígelo en Ventiladores.",
            1 => "Cambia el modo general: lo sigue 1 ventilador.",
            _ => $"Cambia el modo general: lo siguen {followers} ventiladores.",
        };
        OnPropertyChanged(nameof(HasFanModes));
    }

    private void OnFanModeChosen(CurveChoice chosen)
    {
        foreach (var option in FanModes)
            if (option != chosen)
                option.IsChecked = false;
        if (_updatingActive)
            return;
        _lastActiveEdit = DateTime.UtcNow;
        _activeKey = chosen.Value;
        _ = SetActiveAsync(chosen.Value);
    }

    private async Task SetActiveAsync(string? id)
    {
        var result = await FanClient.SetActiveCurveAsync(id);
        _lastActiveEdit = DateTime.UtcNow;
        if (result.Status is not null)
        {
            _fanStatus = result.Status;
            UpdateFanModes();
        }
    }

    // ---------- Ventiladores, memoria y discos ----------

    public IReadOnlyList<FanRowItem> Fans
    {
        get => _fans;
        private set
        {
            // Lista igual: no se vuelve a dibujar.
            if (_fans.SequenceEqual(value))
                return;
            _fans = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NoFans));
            OnPropertyChanged(nameof(FanSummary));
            OnPropertyChanged(nameof(HasFanSummary));
        }
    }

    public bool NoFans => _fans.Count == 0;

    /// <summary>
    /// Línea bajo los ventiladores: «Todo en orden» solo si las reglas de los avisos no ven ningún problema ahora;
    /// si no, el problema más grave en amarillo o rojo.
    /// </summary>
    public string FanSummary => SystemHealth.Summary(_health, _fans.Count(f => f.HasBar));

    public Brush FanSummaryBrush => _health.Count == 0 ? Res("Brush.Good")
        : _health[0].Level == HealthLevel.Critical ? Res("Brush.Critical") : Res("Brush.Warning");

    public string? FanSummaryDetail => _health.Count > 1 ? string.Join("\n", _health.Select(h => h.Text)) : null;

    private IReadOnlyList<HealthIssue> _health = [];

    private void UpdateHealth(SensorSummary? summary)
    {
        var input = new AlertInput(_fanStatus is not null || summary is not null,
            summary?.Cpu?.Temperature?.Value, summary?.Gpu?.Temperature?.Value, AlertMonitor.FanInputs(_fanStatus));
        _health = SystemHealth.Check(input, _fanStatus?.ThermalOverride == true, _fanStatus?.SensorsLost == true, App.UiSettings.Alerts);
        OnPropertyChanged(nameof(FanSummary));
        OnPropertyChanged(nameof(FanSummaryBrush));
        OnPropertyChanged(nameof(FanSummaryDetail));
    }

    public bool HasFanSummary => _fans.Count > 0;

    /// <summary>Recordatorio de que se pueden nombrar los ventiladores, mientras queden sin nombre.</summary>
    public string? FanHint { get => _fanHint; private set { if (Set(ref _fanHint, value)) OnPropertyChanged(nameof(HasFanHint)); } }

    public bool HasFanHint => FanHint is not null;

    public string MemoryUsed { get => _memoryUsed; private set => Set(ref _memoryUsed, value); }
    public string MemoryTotal { get => _memoryTotal; private set => Set(ref _memoryTotal, value); }
    public string MemoryFree { get => _memoryFree; private set => Set(ref _memoryFree, value); }

    /// <summary>Cuadritos de la memoria: encendidos los que están en uso.</summary>
    public IReadOnlyList<bool> MemoryBlockList { get => _memoryBlocks; private set { if (!_memoryBlocks.SequenceEqual(value)) Set(ref _memoryBlocks, value); } }

    public IReadOnlyList<DriveItem> Drives { get => _drives; private set { if (!_drives.SequenceEqual(value)) Set(ref _drives, value); } }

    /// <summary>Un ciclo: lectura actual + historial de las cifras grandes.</summary>
    public async Task<int?> RefreshAsync()
    {
        // Las luces no dependen de los sensores: se piden aunque aún no haya lectura.
        if (ShowLighting)
            ApplyLighting(await LightingClient.GetStatusAsync());

        var snapshot = await SensorClient.GetSnapshotAsync();
        if (snapshot is null)
        {
            Notice = App.Connection.IsConnected
                ? App.Connection.Status?.HardwareNote ?? "Buscando el hardware…"
                : "El servicio de Aethervents no está en marcha: no hay datos de sensores. Pulsa «Iniciar servicio», abajo.";
            if (!App.Connection.IsConnected)
            {
                _fanStatus = null;
                UpdateHealth(null);
            }
            return null;
        }

        Notice = App.Connection.Status?.HardwareNote;
        _fanStatus = await FanClient.GetStatusAsync();
        var summary = SensorSummary.From(snapshot);
        Apply(summary);
        UpdateHealth(summary);
        UpdateFanModes();
        UpdatedText = $"Actualizado cada {snapshot.IntervalMs / 1000.0:0.#} s";

        // Sin líneas visibles no se pide el historial.
        if (Layout.ShowCharts && Tiles.Count > 0)
            await RefreshLinesAsync();
        return snapshot.IntervalMs;
    }

    private void Apply(SensorSummary summary)
    {
        var accent = Res("Brush.Accent");
        var orange = SensorFormat.SeriesBrushes[1];
        var blue = SensorFormat.SeriesBrushes[0];

        _cpuTemp.Set(summary.Cpu?.Temperature, Sub(summary.Cpu?.Name, summary.Cpu?.Temperature?.Max is { } cm ? $"máx. {cm:0} °C" : null));
        _cpuTemp.Brush = orange;
        _cpuTemp.Level = summary.Cpu?.Temperature?.Value is null ? null : SensorFormat.LevelBrush(summary.Cpu.Temperature, HardwareKind.Cpu);
        _gpuTemp.Set(summary.Gpu?.Temperature, Sub(summary.Gpu?.Name, summary.Gpu?.Temperature?.Max is { } gm ? $"máx. {gm:0} °C" : null));
        _gpuTemp.Brush = blue;
        _gpuTemp.Level = summary.Gpu?.Temperature?.Value is null ? null : SensorFormat.LevelBrush(summary.Gpu.Temperature, HardwareKind.Gpu);
        _cpuLoad.Set(summary.Cpu?.Load, Sub(Value(summary.Cpu?.Clock), Value(summary.Cpu?.Power)));
        _cpuLoad.Brush = accent;
        _gpuLoad.Set(summary.Gpu?.Load, Sub(Value(summary.Gpu?.Clock), Value(summary.Gpu?.Power)));
        _gpuLoad.Brush = accent;

        if (summary.Memory is { } mem && mem.Used?.Value is { } used && mem.TotalGb is { } total && total > 0)
        {
            MemoryUsed = used.ToString("0.0", Es);
            MemoryTotal = $"de {total:0} GB en uso";
            MemoryFree = $"{Math.Max(0, total - used).ToString("0.0", Es)} GB libres";
            int on = (int)Math.Round(used / total * MemoryBlocks);
            MemoryBlockList = Enumerable.Range(0, MemoryBlocks).Select(i => i < on).ToArray();
        }
        else
        {
            MemoryUsed = SensorFormat.Value(summary.Memory?.Load);
            MemoryTotal = "en uso";
            MemoryFree = "";
            int on = (int)Math.Round((summary.Memory?.Load?.Value ?? 0) / 100f * MemoryBlocks);
            MemoryBlockList = Enumerable.Range(0, MemoryBlocks).Select(i => i < on).ToArray();
        }

        ApplyFans(summary.Fans);

        Drives = summary.Drives
            .Select(d => new DriveItem(
                d.Name,
                d.UsedSpace?.Value is { } u ? $"{u:0} % ocupado" : "Espacio ocupado: sin dato",
                d.UsedSpace?.Value ?? 0,
                d.UsedSpace?.Value is not null,
                SensorFormat.Value(d.Temperature),
                SensorFormat.LevelBrush(d.Temperature, HardwareKind.Storage)))
            .ToArray();
    }

    private static string? Value(SensorReading? reading) => reading?.Value is null ? null : SensorFormat.Value(reading);

    private static string Sub(string? a, string? b) =>
        string.Join(" · ", new[] { a, b }.Where(x => !string.IsNullOrEmpty(x)));

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>
    /// Una fila por ventilador o grupo (los unidos van juntos), con su nombre y la velocidad que le da
    /// el servicio. Los ocultos y los marcados «sin conectar» no salen. Orden: placa, bomba al final, gráfica.
    /// </summary>
    private void ApplyFans(FanReading[] fans)
    {
        var prefs = SensorPreferencesService.Instance.Current;
        var channels = _fanStatus?.Channels ?? [];
        var byFanId = channels.Where(c => c.FanId is not null).ToDictionary(c => c.FanId!, StringComparer.Ordinal);
        var membersByLeader = channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        var accent = Res("Brush.Accent");
        var good = Res("Brush.Good");
        var neutral = Res("Brush.TextSecondary");

        var rows = new List<(int Order, string Name, FanRowItem Item)>();
        bool anyUnnamed = false;
        foreach (var fan in fans)
        {
            var role = prefs.RoleOf(fan.Sensor.Id);
            if (role == FanRole.Unused)
                continue;

            float?[] rpms = [fan.Sensor.Value];
            FanChannelInfo? channel = null;
            bool everSpun = true;
            if (byFanId.TryGetValue(fan.Sensor.Id, out var ch))
            {
                if (ch.GroupLeader is not null)
                    continue; // unido a otro: sale en la fila de su grupo
                var members = membersByLeader[ch.ControlId].ToArray();
                if (FanVisibility.IsHidden(ch, members))
                    continue;
                rpms = members.Select(m => m.Rpm).Prepend(fan.Sensor.Value).ToArray();
                channel = ch;
                // Las gráficas paran los ventiladores en reposo: ahí 0 RPM es normal, no «sin ventilador».
                everSpun = ch.IsGpu || ch.EverSpun || members.Any(m => m.EverSpun);
            }

            bool pump = role == FanRole.Pump || channel?.LockReason is not null;
            int order = fan.Hardware == HardwareKind.Gpu ? 2 : pump ? 1 : 0;
            anyUnnamed |= !prefs.Names.ContainsKey(fan.Sensor.Id);

            string name = prefs.DisplayName(fan.Sensor.Id, fan.Sensor.Name, SensorKind.Fan);
            string rpm = FanRpmText.For(rpms, channel?.Duty, everSpun).Line;
            double percent = channel?.Duty ?? 0;
            bool empty = !everSpun && channel is not null && FanSlots.IsEmpty(channel, membersByLeader[channel.ControlId]);
            if (empty)
                percent = 0;
            rows.Add((order, name, new FanRowItem(name, pump && !empty ? channel?.Duty ?? 100 : percent, pump && !empty ? good : channel?.Target is not null && !empty ? accent : neutral,
                rpm, !empty && (pump || channel?.Duty is not null))));
        }

        Fans = rows.OrderBy(r => r.Order).ThenBy(r => r.Name, StringComparer.CurrentCulture).Select(r => r.Item).ToArray();
        FanHint = anyUnnamed ? "Ponles nombre en Ventiladores, con el lápiz de cada uno." : null;
    }

    private async Task RefreshLinesAsync()
    {
        var tiles = Tiles.Where(t => t.SensorId is not null).ToArray();
        if (tiles.Length == 0)
            return;
        var history = await SensorClient.GetHistoryAsync(tiles.Select(t => t.SensorId!).Distinct().ToArray(), ChartSeconds);
        if (history is null)
            return;
        foreach (var tile in tiles)
            tile.Values = history.Series.FirstOrDefault(s => s.SensorId == tile.SensorId)?.Values;
    }
}
