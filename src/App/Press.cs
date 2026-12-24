using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Zetsukae.Launcher;

public enum PressKind { Primary, Quiet, Round, Row }

public sealed class Press : Border
{
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly PressKind _kind;
    private readonly Action _act;
    private Color _fill = Look.White, _ink = Look.Black;
    private bool _over, _down;

    public Press(string text, Action act, PressKind kind = PressKind.Quiet)
    {
        _kind = kind;
        _act = act;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Child = _label;
        _label.Text = text;
        if (kind == PressKind.Primary)
        {
            Height = 42;
            MinWidth = 150;
            Padding = new Thickness(26, 0);
            CornerRadius = new CornerRadius(21);
            _label.FontSize = 14.5;
            _label.FontWeight = FontWeight.SemiBold;
        }
        else if (kind == PressKind.Round)
        {
            Width = Height = 42;
            CornerRadius = new CornerRadius(21);
        }
        else if (kind == PressKind.Row)
        {
            Height = 34;
            Padding = new Thickness(14, 0);
            CornerRadius = new CornerRadius(9);
            _label.FontSize = 13;
            _label.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            Height = 28;
            Background = Brushes.Transparent;
            _label.FontSize = 12.5;
        }
        PointerEntered += (_, _) => { _over = true; Paint(); };
        PointerExited += (_, _) => { _over = _down = false; Paint(); };
        PointerPressed += (_, e) => { _down = true; Paint(); e.Handled = true; };
        PointerReleased += (_, e) =>
        {
            bool was = _down;
            _down = false;
            Paint();
            if (was && IsEffectivelyEnabled && new Rect(Bounds.Size).Contains(e.GetPosition(this)))
                Act();
        };
        GotFocus += (_, _) => Paint();
        LostFocus += (_, _) => Paint();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEnabledProperty)
                Paint();
        };
        Paint();
    }

    // Fires before the action, so the menu can close.
    public event Action? Chosen;

    private void Act()
    {
        Chosen?.Invoke();
        _act();
    }

    public string Text
    {
        get => _label.Text ?? "";
        set => _label.Text = value;
    }

    public void Colours(Color fill, Color ink)
    {
        (_fill, _ink) = (fill, ink);
        Paint();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Enter or Key.Space && IsEffectivelyEnabled)
        {
            Act();
            e.Handled = true;
        }
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private void Paint()
    {
        bool on = IsEffectivelyEnabled;
        if (_kind == PressKind.Primary)
        {
            Color fill = !on ? Mix(_fill, Look.Coal, 0.72) : _down ? Mix(_fill, Look.Black, 0.18) : _over || IsFocused ? Mix(_fill, Colors.White, 0.22) : _fill;
            Background = Look.Brush(fill);
            _label.Foreground = Look.Brush(on ? _ink : Look.Faded);
        }
        else if (_kind is PressKind.Round or PressKind.Row)
        {
            bool lit = on && (_over || IsFocused);
            Background = lit ? Look.Brush(Look.White, _down ? 0.2 : 0.12) : _kind == PressKind.Round ? Look.Brush(Look.Edge, 0.8) : Brushes.Transparent;
            _label.Foreground = Look.Brush(Look.White, on ? 0.92 : 0.35);
        }
        else
        {
            bool lit = on && (_over || IsFocused);
            _label.Foreground = Look.Brush(lit ? Look.White : Look.Faded, on ? 1 : 0.45);
            _label.TextDecorations = lit ? TextDecorations.Underline : null;
        }
    }
}
