using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using Aethervents.Core.Fans;
using Aethervents.Core.Sensors;
using Aethervents.UI.Services;

namespace Aethervents.UI.ViewModels;

// Ventiladores: sondeo del servicio, órdenes y aviso de otros programas que controlan los ventiladores.
public sealed partial class FanControlViewModel
{
    // ---------- Sondeo y órdenes ----------

    public async Task<int?> RefreshAsync()
    {
        await CheckConflictsAsync();
        var status = await FanClient.GetStatusAsync();
        if (status is null)
        {
            Notice = "El servicio de Aethervents no está en marcha: no se pueden controlar los ventiladores.";
            return RefreshMs;
        }
        // Las temperaturas de todos los sensores solo hacen falta en la pestaña Curvas.
        if (ShowCurves && await SensorClient.GetSnapshotAsync() is { } sensors)
            ApplySensors(sensors);
        ApplyStatus(status);
        return RefreshMs;
    }

    public async Task SetAsync(FanGroupViewModel group, FanMode mode, float? duty, string? curveId) =>
        Apply(await FanClient.SetAsync(group.ControlId, mode, duty, curveId));

    public async Task UnlockPumpAsync(FanGroupViewModel group)
    {
        if (PumpUnlock.IsElevated)
        {
            if (PumpUnlock.Confirm(group.Name))
                Apply(await FanClient.UnlockPumpAsync(group.ControlId));
            return;
        }
        // Sin permisos elevados: Windows pide permiso y la copia elevada confirma y manda la orden.
        Error = await PumpUnlock.RunElevatedAsync(group.ControlId);
        if (await FanClient.GetStatusAsync() is { } status)
            ApplyStatus(status);
    }

    public async Task IdentifyAsync(FanGroupViewModel group) =>
        Apply(await FanClient.IdentifyAsync(group.ControlId));

    public async Task JoinAsync(string memberId, string? leaderId) =>
        Apply(await FanClient.JoinAsync(memberId, leaderId));

    /// <summary>Recoloca las tarjetas tras ocultar o mostrar una.</summary>
    public void Relayout()
    {
        _layoutKey = "";
        if (_status is not null)
            ApplyStatus(_status);
    }

    private void Apply(FanResult result)
    {
        Error = result.Error;
        if (result.Status is not null)
            ApplyStatus(result.Status);
    }

    internal void ApplyStatus(FanStatus status)
    {
        _status = status;
        Notice = status.Available ? null : status.Note;
        Thermal = status.SensorsLost
            ? "Sin lectura de temperatura de la CPU: los ventiladores controlados han vuelto a la BIOS."
            : status.ThermalOverride
                ? "Temperatura alta: los ventiladores controlados están al 100 % hasta que baje."
                : null;
        RefreshLibrary();

        // Una tarjeta por canal que no esté unido a otro.
        var follow = BuildFollowOptions();
        var membersByLeader = status.Channels.Where(c => c.GroupLeader is not null).ToLookup(c => c.GroupLeader!);
        var leaders = status.Channels.Where(c => c.GroupLeader is null).ToArray();
        int followers = FanSlots.Followers(status.Channels);
        _followersShort = followers switch
        {
            0 => "ningún ventilador lo sigue",
            1 => "lo sigue 1 ventilador",
            _ => $"lo siguen {followers} ventiladores",
        };
        OnPropertyChanged(nameof(ActiveSummary));
        FollowersText = followers switch
        {
            0 => "Ningún ventilador sigue el modo general: elígelo en el desplegable de cada uno.",
            1 => "Lo sigue 1 ventilador. También se cambia desde el icono de la bandeja y desde Inicio.",
            _ => $"Lo siguen {followers} ventiladores. También se cambia desde el icono de la bandeja y desde Inicio.",
        };

        foreach (var leader in leaders)
        {
            if (!_groups.TryGetValue(leader.ControlId, out var group))
                _groups[leader.ControlId] = group = new FanGroupViewModel(this, leader);
            group.Update(leader, membersByLeader[leader.ControlId].ToArray(), status.Channels, follow);
        }

        string key = string.Join('|', leaders.Select(l =>
            $"{l.ControlId}:{_groups[l.ControlId].IsHidden}:{string.Join(',', membersByLeader[l.ControlId].Select(m => m.ControlId))}"));
        if (key == _layoutKey)
            return;
        _layoutKey = key;

        BoardGroups.Clear();
        GpuGroups.Clear();
        HiddenGroups.Clear();
        VisibleGroups.Clear();
        foreach (var leader in leaders)
        {
            var group = _groups[leader.ControlId];
            (group.IsHidden ? HiddenGroups : leader.IsGpu ? GpuGroups : BoardGroups).Add(group);
        }
        // Mosaico: primero la placa, luego la gráfica.
        foreach (var group in BoardGroups.Concat(GpuGroups))
            VisibleGroups.Add(group);
        // Si el ventilador abierto ya no tiene tarjeta (se unió a otro), se cierra el panel.
        if (EditingGroup is { } editing && !leaders.Any(l => l.ControlId == editing.ControlId))
            EditingGroup = null;
        OnPropertyChanged(nameof(HasGpuGroups));
        OnPropertyChanged(nameof(HasHidden));
        OnPropertyChanged(nameof(HasUntested));
        OnPropertyChanged(nameof(HiddenTitle));
    }

    /// <summary>Otro programa de ventiladores abierto a la vez se pelearía por el mismo chip.</summary>
    private async Task CheckConflictsAsync()
    {
        if (DateTime.UtcNow - _lastConflictCheck < ConflictCheckEvery)
            return;
        _lastConflictCheck = DateTime.UtcNow;

        string[] names = ["FanControl", "MSIAfterburner"];
        var running = await Task.Run(() => names.Where(n =>
        {
            var processes = Process.GetProcessesByName(n);
            foreach (var p in processes)
                p.Dispose();
            return processes.Length > 0;
        }).ToArray());

        Conflict = running.Length > 0
            ? $"{string.Join(" y ", running.Select(n => n == "MSIAfterburner" ? "MSI Afterburner" : "Fan Control"))} está abierto: " +
              "ciérralo antes de usar este control, o los dos programas se pelearán por los mismos ventiladores."
            : null;
    }
}
