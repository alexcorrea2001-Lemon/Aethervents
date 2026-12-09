using System.Drawing;
using System.Windows.Forms;

namespace Aethervents.UI.Services;

/// <summary>Icono de Aethervents en la bandeja del sistema, con menú Abrir / Salir.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private bool _hintShown;

    public TrayIcon(Action open, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir Aethervents", null, (_, _) => open());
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

    /// <summary>La primera vez que se cierra la ventana, avisa de que la aplicación sigue en la bandeja.</summary>
    public void ShowHint()
    {
        if (_hintShown || !App.UiSettings.Notifications)
            return;
        _hintShown = true;
        _icon.ShowBalloonTip(4000, "Aethervents sigue en la bandeja",
            "Haz doble clic en el icono para volver a abrirlo. Puedes cambiarlo en Settings.", ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Icon?.Dispose();
        _icon.Dispose();
    }
}
