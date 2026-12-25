using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using Aethervents.Core.Fans;

namespace Aethervents.UI.Controls;

/// <summary>
/// Curva de velocidad clásica: temperatura (eje X) contra porcentaje (eje Y).
/// Si es editable: arrastrar un punto lo mueve, doble clic en un hueco añade uno y clic derecho
/// en un punto lo quita. Al soltar, la curva nueva se publica en <see cref="Points"/> (enlace de dos sentidos).
/// Marca la temperatura actual y la velocidad que le corresponde.
/// </summary>
public sealed class FanCurveEditor : FrameworkElement
{
    private const double MinTempAxis = 20, MaxTempAxis = 100;
    private const double Left = 46, Right = 14, Top = 12, Bottom = 30;
    private const double HitRadius = 11;

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(FanCurvePoint[]), typeof(FanCurveEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((FanCurveEditor)d).OnPointsChanged()));

    public static readonly DependencyProperty IsEditableProperty = DependencyProperty.Register(
        nameof(IsEditable), typeof(bool), typeof(FanCurveEditor),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, e) => ((FanCurveEditor)d).Focusable = (bool)e.NewValue));

    public static readonly DependencyProperty CurrentTemperatureProperty = DependencyProperty.Register(
        nameof(CurrentTemperature), typeof(double?), typeof(FanCurveEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private List<FanCurvePoint> _working = [];
    private int _dragIndex = -1;
    private int _hoverIndex = -1;
    private int _keyIndex;
    private bool _keyEditing;

    public FanCurveEditor()
    {
        Focusable = false;
        ClipToBounds = true;
        SetResourceReference(FocusVisualStyleProperty, "Focus.Ring");
        AutomationProperties.SetName(this, "Curva: velocidad según la temperatura");
        AutomationProperties.SetHelpText(this, "Flechas izquierda y derecha eligen el punto; arriba y abajo cambian su velocidad. Con Control, izquierda y derecha cambian su temperatura. Insertar añade un punto y Suprimir lo quita.");
    }

    public FanCurvePoint[]? Points
    {
        get => (FanCurvePoint[]?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public bool IsEditable
    {
        get => (bool)GetValue(IsEditableProperty);
        set => SetValue(IsEditableProperty, value);
    }

    public double? CurrentTemperature
    {
        get => (double?)GetValue(CurrentTemperatureProperty);
        set => SetValue(CurrentTemperatureProperty, value);
    }

    private void OnPointsChanged()
    {
        // Mientras se arrastra, manda la copia local: el sondeo no debe mover el punto bajo el ratón.
        if (_dragIndex < 0 && !_keyEditing)
            _working = Points?.ToList() ?? [];
    }

    // ---------- Coordenadas ----------

    private Rect Plot => new(Left, Top, Math.Max(1, ActualWidth - Left - Right), Math.Max(1, ActualHeight - Top - Bottom));

    private Point ToScreen(double temp, double duty)
    {
        var p = Plot;
        double x = p.Left + (Math.Clamp(temp, MinTempAxis, MaxTempAxis) - MinTempAxis) / (MaxTempAxis - MinTempAxis) * p.Width;
        double y = p.Bottom - duty / 100 * p.Height;
        return new Point(x, y);
    }

    private (double Temp, double Duty) FromScreen(Point point)
    {
        var p = Plot;
        double temp = MinTempAxis + (point.X - p.Left) / p.Width * (MaxTempAxis - MinTempAxis);
        double duty = (p.Bottom - point.Y) / p.Height * 100;
        return (temp, duty);
    }

    // ---------- Dibujo ----------

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 80 || ActualHeight < 60)
            return;

        var plot = Plot;
        var border = (Brush)FindResource("Brush.Border");
        var text = (Brush)FindResource("Brush.TextSecondary");
        var accent = (Brush)FindResource("Brush.Accent");
        var card = (Brush)FindResource("Brush.Card");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        // Zona por debajo del mínimo permitido.
        var minTop = ToScreen(MinTempAxis, FanLimits.MinDuty).Y;
        var shade = border.Clone();
        shade.Opacity = 0.25;
        shade.Freeze();
        dc.DrawRectangle(shade, null, new Rect(plot.Left, minTop, plot.Width, plot.Bottom - minTop));

        var grid = new Pen(border, 1) { DashStyle = DashStyles.Dash };
        grid.Freeze();
        for (int gridDuty = 0; gridDuty <= 100; gridDuty += 10)
        {
            double y = Math.Round(ToScreen(MinTempAxis, gridDuty).Y) + 0.5;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            DrawText(dc, $"{gridDuty} %", new Point(plot.Left - 8, y), text, dpi, HorizontalAlignment.Right);
        }
        for (int temp = (int)MinTempAxis; temp <= MaxTempAxis; temp += 10)
        {
            double x = Math.Round(ToScreen(temp, 0).X) + 0.5;
            dc.DrawLine(grid, new Point(x, plot.Top), new Point(x, plot.Bottom));
            DrawText(dc, $"{temp}°", new Point(x, plot.Bottom + 14), text, dpi, HorizontalAlignment.Center);
        }

        // Zonas de uso: reposo, carga media y carga alta, con su nombre abajo.
        double x45 = Math.Round(ToScreen(ZoneIdle, 0).X) + 0.5;
        double x75 = Math.Round(ToScreen(ZoneHigh, 0).X) + 0.5;
        var zonePen = new Pen(border, 2);
        zonePen.Freeze();
        dc.DrawLine(zonePen, new Point(x45, plot.Bottom - 22), new Point(x45, plot.Bottom));
        dc.DrawLine(zonePen, new Point(x75, plot.Bottom - 22), new Point(x75, plot.Bottom));
        DrawText(dc, $"Reposo (<{ZoneIdle:0} °C)", new Point((plot.Left + x45) / 2, plot.Bottom - 10), text, dpi, HorizontalAlignment.Center);
        DrawText(dc, "Carga media", new Point((x45 + x75) / 2, plot.Bottom - 10), text, dpi, HorizontalAlignment.Center);
        DrawText(dc, $"Carga alta (>{ZoneHigh:0} °C)", new Point((x75 + plot.Right) / 2, plot.Bottom - 10), text, dpi, HorizontalAlignment.Center);

        if (_working.Count == 0)
            return;

        // Relleno bajo la curva, del acento a transparente.
        if (accent is SolidColorBrush solid)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(plot.Left, plot.Bottom), true, true);
                ctx.LineTo(ToScreen(MinTempAxis, _working[0].Duty), false, false);
                foreach (var point in _working)
                    ctx.LineTo(ToScreen(point.Temp, point.Duty), false, false);
                ctx.LineTo(ToScreen(MaxTempAxis, _working[^1].Duty), false, false);
                ctx.LineTo(new Point(plot.Right, plot.Bottom), false, false);
            }
            area.Freeze();
            var c = solid.Color;
            var fill = new LinearGradientBrush(Color.FromArgb(0x55, c.R, c.G, c.B), Color.FromArgb(0x05, c.R, c.G, c.B), 90);
            fill.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        // Curva, prolongada en horizontal hasta los bordes.
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(ToScreen(MinTempAxis, _working[0].Duty), false, false);
            foreach (var point in _working)
                ctx.LineTo(ToScreen(point.Temp, point.Duty), true, true);
            ctx.LineTo(ToScreen(MaxTempAxis, _working[^1].Duty), true, true);
        }
        geometry.Freeze();
        var curvePen = new Pen(accent, 2.5) { LineJoin = PenLineJoin.Round };
        curvePen.Freeze();
        dc.DrawGeometry(null, curvePen, geometry);

        // Temperatura actual.
        if (CurrentTemperature is { } current && FanCurves.DutyFor(_working, (float)current) is { } duty)
        {
            var at = ToScreen(current, duty);
            var marker = new Pen(text, 1) { DashStyle = DashStyles.Dot };
            marker.Freeze();
            dc.DrawLine(marker, new Point(at.X, plot.Top), new Point(at.X, plot.Bottom));
            dc.DrawEllipse(text, null, at, 4, 4);
            // Etiqueta en una cajita junto al punto.
            var label = new FormattedText($"{current:0} °C → {duty:0} %", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, (Brush)FindResource("Brush.Text"), dpi);
            double bx = Math.Clamp(at.X - label.Width / 2 - 8, plot.Left, plot.Right - label.Width - 16);
            double by = Math.Max(plot.Top, at.Y - label.Height - 22);
            var box = new Rect(bx, by, label.Width + 16, label.Height + 8);
            dc.DrawRoundedRectangle(card, new Pen(border, 1), box, 6, 6);
            dc.DrawText(label, new Point(box.Left + 8, box.Top + 4));
        }

        // Puntos.
        for (int i = 0; i < _working.Count; i++)
        {
            var at = ToScreen(_working[i].Temp, _working[i].Duty);
            bool active = i == _dragIndex || i == _hoverIndex || (IsKeyboardFocused && i == _keyIndex);
            double r = !IsEditable ? 3.5 : active ? 8 : 6;
            dc.DrawEllipse(card, new Pen(accent, 2.5), at, r, r);
            if (IsEditable && active)
                DrawText(dc, $"{_working[i].Temp:0} °C · {_working[i].Duty:0} %", new Point(at.X, at.Y - 18),
                    (Brush)FindResource("Brush.Text"), dpi, HorizontalAlignment.Center);
        }
    }

    /// <summary>Límites de las zonas dibujadas: reposo por debajo, carga alta por encima.</summary>
    private const double ZoneIdle = 45, ZoneHigh = 75;

    private void DrawText(DrawingContext dc, string value, Point anchor, Brush brush, double dpi, HorizontalAlignment align)
    {
        var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, brush, dpi);
        double x = align switch
        {
            HorizontalAlignment.Right => anchor.X - text.Width,
            HorizontalAlignment.Center => anchor.X - text.Width / 2,
            _ => anchor.X,
        };
        dc.DrawText(text, new Point(x, anchor.Y - text.Height / 2));
    }

    // ---------- Ratón ----------

    private int HitTest(Point mouse)
    {
        for (int i = 0; i < _working.Count; i++)
        {
            var at = ToScreen(_working[i].Temp, _working[i].Duty);
            if ((at - mouse).Length <= HitRadius)
                return i;
        }
        return -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEditable)
            return;
        var mouse = e.GetPosition(this);
        int hit = HitTest(mouse);

        if (e.ClickCount == 2 && hit < 0 && _working.Count < FanCurves.MaxPoints)
        {
            // Doble clic en un hueco: punto nuevo en esa temperatura, sobre la curva.
            var (temp, _) = FromScreen(mouse);
            float t = (float)Math.Round(Math.Clamp(temp, MinTempAxis, MaxTempAxis));
            if (_working.Any(p => p.Temp == t))
                return;
            float d = FanCurves.DutyFor(_working, t) ?? 50;
            _working.Add(new FanCurvePoint(t, d));
            _working.Sort((a, b) => a.Temp.CompareTo(b.Temp));
            Commit();
            e.Handled = true;
            return;
        }

        if (hit >= 0)
        {
            _dragIndex = hit;
            CaptureMouse();
            e.Handled = true;
            InvalidateVisual();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsEditable)
            return;
        var mouse = e.GetPosition(this);

        if (_dragIndex < 0)
        {
            int hover = HitTest(mouse);
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                Cursor = hover >= 0 ? Cursors.Hand : null;
                InvalidateVisual();
            }
            return;
        }

        // Cada punto se queda entre sus vecinos, dentro del rango de la gráfica y por encima del mínimo.
        var (temp, duty) = FromScreen(mouse);
        double minT = _dragIndex > 0 ? _working[_dragIndex - 1].Temp + 1 : MinTempAxis;
        double maxT = _dragIndex < _working.Count - 1 ? _working[_dragIndex + 1].Temp - 1 : MaxTempAxis;
        float t = (float)Math.Round(Math.Clamp(temp, minT, Math.Max(minT, maxT)));
        float d = (float)Math.Round(Math.Clamp(duty, FanLimits.MinDuty, FanLimits.MaxDuty));
        _working[_dragIndex] = new FanCurvePoint(t, d);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragIndex < 0)
            return;
        _dragIndex = -1;
        ReleaseMouseCapture();
        Commit();
        e.Handled = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (!IsEditable)
            return;
        int hit = HitTest(e.GetPosition(this));
        if (hit >= 0 && _working.Count > FanCurves.MinPoints)
        {
            _working.RemoveAt(hit);
            _hoverIndex = -1;
            Commit();
            e.Handled = true;
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex >= 0 && _dragIndex < 0)
        {
            _hoverIndex = -1;
            InvalidateVisual();
        }
    }

    // ---------- Teclado (C3) ----------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEditable || _working.Count == 0)
            return;
        _keyIndex = Math.Clamp(_keyIndex, 0, _working.Count - 1);
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Left or Key.Right when !ctrl:
                _keyIndex = Math.Clamp(_keyIndex + (e.Key == Key.Right ? 1 : -1), 0, _working.Count - 1);
                InvalidateVisual();
                break;
            case Key.Left or Key.Right:
                Edit(CurveKeys.Move(_working, _keyIndex, e.Key == Key.Right ? 1 : -1, 0), _keyIndex);
                break;
            case Key.Up or Key.Down:
                Edit(CurveKeys.Move(_working, _keyIndex, 0, e.Key == Key.Up ? 1 : -1), _keyIndex);
                break;
            case Key.Insert:
                var (added, at) = CurveKeys.Add(_working, _keyIndex);
                Edit(added, at);
                break;
            case Key.Delete:
                Edit(CurveKeys.Remove(_working, _keyIndex), Math.Max(0, _keyIndex - 1));
                break;
            default:
                return;
        }
        e.Handled = true;
        Announce();
    }

    /// <summary>Se ve al momento, pero se guarda al soltar la tecla: mantenerla pulsada no manda una curva por cada paso.</summary>
    private void Edit(List<FanCurvePoint> points, int index)
    {
        if (points.SequenceEqual(_working))
            return;
        _keyEditing = true;
        _working = points;
        _keyIndex = index;
        InvalidateVisual();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        FinishKeys();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        FinishKeys();
        InvalidateVisual();
    }

    private void FinishKeys()
    {
        if (!_keyEditing)
            return;
        _keyEditing = false;
        Commit();
    }

    /// <summary>El punto elegido, como lo lee el Narrador.</summary>
    internal string KeyPointText => _working.Count == 0 ? ""
        : $"Punto {Math.Clamp(_keyIndex, 0, _working.Count - 1) + 1} de {_working.Count}: "
          + $"{_working[Math.Clamp(_keyIndex, 0, _working.Count - 1)].Temp:0} grados, {_working[Math.Clamp(_keyIndex, 0, _working.Count - 1)].Duty:0} por ciento";

    private string _announced = "";

    private void Announce()
    {
        string text = KeyPointText;
        if (text != _announced && UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, _announced, text);
        _announced = text;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(FanCurveEditor owner) : FrameworkElementAutomationPeer(owner), IValueProvider
    {
        public bool IsReadOnly => true;
        public string Value => ((FanCurveEditor)Owner).KeyPointText;
        public void SetValue(string value) => throw new InvalidOperationException();
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);
        protected override string GetClassNameCore() => nameof(FanCurveEditor);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
    }

    private void Commit()
    {
        Points = [.. _working];
        InvalidateVisual();
    }
}
