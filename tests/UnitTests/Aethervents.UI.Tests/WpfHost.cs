using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Comparten un hilo, un tema y un servicio de mentira: de una en una.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Aethervents.UI.Tests;

/// <summary>Un hilo de interfaz con la aplicación y sus estilos, compartido por todas las pruebas.</summary>
public sealed class WpfHost
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                App.OnlyResources = true;
                var app = new App();
                app.InitializeComponent();
                app.Resources["Brush.Accent"] = new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6));
                app.Resources["Brush.AccentSoft"] = new SolidColorBrush(Color.FromArgb(0x33, 0x8B, 0x5C, 0xF6));
                ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception ex)
            {
                ready.SetException(ex);
                return;
            }
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    public static void Run(Action test) => Ui.Value.Invoke(test);

    /// <summary>Deja que la interfaz procese enlaces, medidas y dibujo.</summary>
    public static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Ventana fuera de la pantalla con un hueco para la vista, como la ventana principal.</summary>
    public static (Window Window, ContentControl Content) Open(object view, double width = 1240, double height = 900)
    {
        var content = new ContentControl { Content = view, Margin = new Thickness(24) };
        var window = new Window
        {
            Content = content, Width = width, Height = height, Left = -5000, Top = 0,
            ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
        };
        window.SetResourceReference(Control.BackgroundProperty, "Brush.Window");
        window.Show();
        Pump();
        return (window, content);
    }

    public static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            foreach (var inner in Find<T>(child))
                yield return inner;
        }
    }

    /// <summary>«Dark» o «Light», como hace ThemeManager (el tema es el primer diccionario).</summary>
    public static void UseTheme(string name)
    {
        System.Windows.Application.Current.Resources.MergedDictionaries[0] =
            new ResourceDictionary { Source = new Uri($"pack://application:,,,/Aethervents;component/Themes/{name}.xaml") };
        Pump();
    }

    /// <summary>Guarda una foto de la ventana si se pide con la variable AETHERVENTS_CAPTURAS (una carpeta).</summary>
    public static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("AETHERVENTS_CAPTURAS") is not { Length: > 0 } folder)
            return;
        Pump();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
