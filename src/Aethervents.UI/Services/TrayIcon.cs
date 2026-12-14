using System.Drawing;
using System.Windows.Forms;
using Aethervents.Core.Fans;
using Aethervents.Core.Lighting;

namespace Aethervents.UI.Services;

/// <summary>
/// Icono de Aethervents en la bandeja del sistema. Clic derecho: abrir, ventiladores, iluminación, perfil y salir.
/// El modo se lee del servicio cada vez que se abre el menú.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _fanMenu;
    private readonly ToolStripMenuItem _lightMenu;
    private readonly ToolStripMenuItem _profileMenu;
    private bool _hintShown;

    public TrayIcon(Action open, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir Aethervents", null, (_, _) => open());
        menu.Items.Add(new ToolStripSeparator());

        // Las opciones (BIOS y cada curva, también las propias) se rellenan al abrir el menú.
        _fanMenu = new ToolStripMenuItem("Ventiladores");
        _fanMenu.DropDownItems.Add(new ToolStripMenuItem("Cargando…") { Enabled = false });
        menu.Items.Add(_fanMenu);
        _lightMenu = new ToolStripMenuItem("Iluminación");
        _lightMenu.DropDownItems.Add(new ToolStripMenuItem("Cargando…") { Enabled = false });
        menu.Items.Add(_lightMenu);
        _profileMenu = new ToolStripMenuItem("Perfil");
        _profileMenu.DropDownItems.Add(new ToolStripMenuItem("Cargando…") { Enabled = false });
        menu.Items.Add(_profileMenu);
        menu.Opening += async (_, _) =>
        {
            await RefreshFanMenuAsync();
            await RefreshLightMenuAsync();
            await RefreshProfileMenuAsync();
        };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => exit());

        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("aethervents.ico")
                           ?? throw new InvalidOperationException("Falta el icono embebido aethervents.ico.");

        _icon = new NotifyIcon
        {
            Icon = new Icon(stream),
            Text = "Aethervents",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => open();
    }

    private async Task RefreshFanMenuAsync()
    {
        var status = await FanClient.GetStatusAsync();
        _fanMenu.Enabled = status?.Available == true;
        _fanMenu.ToolTipText = status is null ? "El servicio no está en marcha." : status.Note;
        if (status is null)
            return;

        _fanMenu.DropDownItems.Clear();
        var options = (status.Curves ?? [])
            .Select(c => (Id: (string?)c.Id, c.Name))
            .Prepend((Id: null, Name: "BIOS"));
        foreach (var (id, name) in options)
        {
            var item = new ToolStripMenuItem(name) { Checked = id == status.ActiveCurveId };
            item.Click += async (_, _) => await SetActiveAsync(id);
            _fanMenu.DropDownItems.Add(item);
        }
    }

    /// <summary>Perfiles; marca el que está en uso.</summary>
    private async Task RefreshProfileMenuAsync()
    {
        var status = await ProfilesClient.GetStatusAsync();
        _profileMenu.Enabled = status is not null && status.Profiles.Length > 0;
        _profileMenu.ToolTipText = status?.Note;
        if (status is null)
            return;

        _profileMenu.DropDownItems.Clear();
        foreach (var profile in status.Profiles)
        {
            string id = profile.Id;
            var item = new ToolStripMenuItem(profile.Name) { Checked = id == status.InUseId };
            item.Click += async (_, _) =>
            {
                var result = await ProfilesClient.ApplyAsync(id);
                if (result.Error is not null)
                    _icon.ShowBalloonTip(4000, "No se pudo cambiar de perfil", result.Error, ToolTipIcon.Warning);
            };
            _profileMenu.DropDownItems.Add(item);
        }
    }

    /// <summary>Modos de luz y desactivar; marca el actual.</summary>
    private async Task RefreshLightMenuAsync()
    {
        var status = await LightingClient.GetStatusAsync();
        _lightMenu.Enabled = status is not null;
        if (status is null)
            return;

        _lightMenu.DropDownItems.Clear();
        foreach (var mode in LightingEffects.GeneralModes)
        {
            var item = new ToolStripMenuItem(LightingEffects.ModeName(mode))
            {
                Checked = status.Settings.Enabled && status.Settings.Mode == mode,
            };
            item.Click += async (_, _) =>
            {
                var settings = status.Settings.Clone();
                settings.Enabled = true;
                settings.SetAllMode(mode);
                await SetLightingAsync(settings);
            };
            _lightMenu.DropDownItems.Add(item);
        }
        _lightMenu.DropDownItems.Add(new ToolStripSeparator());
        var off = new ToolStripMenuItem("No controlar las luces") { Checked = !status.Settings.Enabled };
        off.Click += async (_, _) =>
        {
            var settings = status.Settings.Clone();
            settings.Enabled = false;
            await SetLightingAsync(settings);
        };
        _lightMenu.DropDownItems.Add(off);
    }

    private async Task SetLightingAsync(LightingSettings settings)
    {
        var result = await LightingClient.SetAsync(settings);
        if (result.Error is not null)
            _icon.ShowBalloonTip(4000, "No se pudo cambiar la iluminación", result.Error, ToolTipIcon.Warning);
        else
            OpenRgbLauncher.EnsureRunning(result.Status);
    }

    private async Task SetActiveAsync(string? curveId)
    {
        var result = await FanClient.SetActiveCurveAsync(curveId);
        if (result.Error is not null)
            _icon.ShowBalloonTip(4000, "No se pudo cambiar el modo", result.Error, ToolTipIcon.Warning);
    }

    /// <summary>La primera vez que se cierra la ventana, avisa de que la aplicación sigue en la bandeja.</summary>
    public void ShowHint()
    {
        if (_hintShown || !App.UiSettings.Notifications)
            return;
        _hintShown = true;
        _icon.ShowBalloonTip(4000, "Aethervents sigue en la bandeja",
            "Haz doble clic en el icono para volver a abrirlo. Puedes cambiarlo en Ajustes.", ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Icon?.Dispose();
        _icon.Dispose();
    }
}
