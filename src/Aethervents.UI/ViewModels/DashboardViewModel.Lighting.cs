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

// Inicio: tarjeta de iluminación (modo general y dispositivos).
public sealed partial class DashboardViewModel
{
    // ---------- Iluminación ----------

    /// <summary>Si Aethervents controla las luces. Cambiarlo aquí se guarda al momento.</summary>
    public bool LightingEnabled
    {
        get => _lightingSettings?.Enabled ?? false;
        set
        {
            if (_lightingSettings is null || _lightingSettings.Enabled == value)
                return;
            _lightingSettings.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightingActive));
            _ = SaveLightingAsync();
        }
    }

    /// <summary>Hay servicio y estado de luces (si no, la tarjeta solo muestra la nota).</summary>
    public bool LightingAvailable => _lightingSettings is not null;

    /// <summary>Activa y conectada: se ven los modos y los dispositivos.</summary>
    public bool LightingActive => LightingEnabled && _lighting?.Connected == true;

    /// <summary>Los modos comunes: cambian el modo de todos los dispositivos (cada uno conserva su color, brillo y tramos).</summary>
    public IReadOnlyList<LightingModeItem> LightingModes { get; }

    public ObservableCollection<LightingDeviceLine> LightingDevices { get; } = [];

    /// <summary>«2 con ajuste propio», o por qué no hay conexión.</summary>
    public string? LightingNote
    {
        get => _lightingNote;
        private set
        {
            if (Set(ref _lightingNote, value))
                OnPropertyChanged(nameof(HasLightingNote));
        }
    }

    public bool HasLightingNote => !string.IsNullOrEmpty(LightingNote);

    /// <summary>Activa, sin conexión y con la ruta de OpenRGB puesta: se ofrece abrirlo.</summary>
    public bool CanOpenOpenRgb => LightingEnabled && _lighting?.Connected != true
        && OpenRgbLauncher.FindPath() is not null;

    public RelayCommand OpenLightingCommand { get; }
    public RelayCommand OpenFansCommand { get; }
    public RelayCommand OpenOpenRgbCommand { get; }

    private void ApplyLighting(LightingStatus? status)
    {
        _lighting = status;
        // Lo que diga el servicio, salvo justo después de un clic.
        if (status is not null && DateTime.UtcNow - _lastLightingEdit >= ActiveEditHold)
        {
            _lightingSettings = status.Settings.Clone();
            // Ya no hay interruptor general: si estaban desactivadas, se activan.
            if (!_lightingSettings.Enabled)
            {
                _lightingSettings.Enabled = true;
                _lastLightingEdit = DateTime.UtcNow;
                _ = SaveLightingAsync();
            }
            _updatingLighting = true;
            foreach (var item in LightingModes)
                item.Option.IsChecked = item.Option.Value == _lightingSettings.Mode;
            _updatingLighting = false;
        }
        else if (status is null)
        {
            _lightingSettings = null;
        }

        var shown = status is { Connected: true } ? status.Devices.Where(d => d.Enabled).ToArray() : [];
        if (!shown.Select(d => d.Key).SequenceEqual(LightingDevices.Select(l => l.Key)))
        {
            LightingDevices.Clear();
            foreach (var d in shown)
            {
                string key = d.Key;
                LightingDevices.Add(new LightingDeviceLine(key, d.Name, new RelayCommand(_ => MainViewModel.Current?.OpenLighting(key))));
            }
        }
        for (int i = 0; i < shown.Length; i++)
        {
            var d = shown[i];
            var line = LightingDevices[i];
            line.Color = d.CurrentColor is { } hex ? LightingEffectEditor.ToBrush(hex) : Brushes.Transparent;
            line.ModeText = LightingEffects.ModeName(d.Mode);
        }

        LightingNote = status is null ? "El servicio de Aethervents no está en marcha."
            : !status.Settings.Enabled ? "Aethervents no está controlando las luces."
            : !status.Connected ? status.Note ?? "Sin conexión con OpenRGB."
            : null;

        foreach (var name in new[] { nameof(LightingEnabled), nameof(LightingAvailable), nameof(LightingActive), nameof(CanOpenOpenRgb) })
            OnPropertyChanged(name);
    }

    private void OnLightingModeChosen(ChoiceOption<LightingMode> chosen)
    {
        foreach (var item in LightingModes)
            if (item.Option != chosen)
                item.Option.IsChecked = false;
        if (_updatingLighting || _lightingSettings is null)
            return;
        _lightingSettings.SetAllMode(chosen.Value);
        _ = SaveLightingAsync();
    }

    private async Task SaveLightingAsync()
    {
        if (_lightingSettings is null)
            return;
        _lastLightingEdit = DateTime.UtcNow;
        var result = await LightingClient.SetAsync(_lightingSettings.Clone());
        _lastLightingEdit = DateTime.UtcNow;
        if (result.Status is not null)
        {
            // La respuesta ya trae lo guardado; se aplica y se mantiene la espera para que un refresco
            // pedido antes del cambio no lo deshaga.
            _lastLightingEdit = DateTime.MinValue;
            ApplyLighting(result.Status);
            _lastLightingEdit = DateTime.UtcNow;
        }
    }
}
