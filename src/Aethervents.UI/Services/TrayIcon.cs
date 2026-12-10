using System.Drawing;
using System.Windows.Forms;
using Aethervents.Core.Fans;

namespace Aethervents.UI.Services;

/// <summary>
/// Icono de Aethervents en la bandeja del sistema. Clic derecho: abrir, modo de los ventiladores y salir.
/// El modo se lee del servicio cada vez que se abre el menú.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _fanMenu;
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
        menu.Opening += async (_, _) => await RefreshFanMenuAsync();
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
