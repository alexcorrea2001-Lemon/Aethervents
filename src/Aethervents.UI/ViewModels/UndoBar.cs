using System.Windows.Threading;

namespace Aethervents.UI.ViewModels;

/// <summary>Aviso de «Eliminado · Deshacer» que sale abajo unos segundos después de borrar algo.</summary>
public sealed class UndoBar : ObservableObject
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(8) };
    private Action? _undo;
    private string _text = "";
    private bool _isVisible;

    public UndoBar()
    {
        _timer.Tick += (_, _) => Hide();
        UndoCommand = new RelayCommand(_ =>
        {
            var undo = _undo;
            Hide();
            undo?.Invoke();
        });
    }

    public string Text { get => _text; private set => Set(ref _text, value); }
    public bool IsVisible { get => _isVisible; private set => Set(ref _isVisible, value); }
    public RelayCommand UndoCommand { get; }

    public void Show(string text, Action undo)
    {
        _undo = undo;
        Text = text;
        IsVisible = true;
        _timer.Stop();
        _timer.Start();
    }

    public void Hide()
    {
        _timer.Stop();
        _undo = null;
        IsVisible = false;
    }
}
