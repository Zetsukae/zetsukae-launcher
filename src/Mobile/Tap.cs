using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Zetsukae.Launcher.Mobile;

// Colours of the desktop launcher.
internal static class Ink
{
    public static readonly Color Black = Color.Parse("#0b0b0e");
    public static readonly Color Coal = Color.Parse("#15151b");
    public static readonly Color White = Color.Parse("#f3f3f1");
    public static readonly Color Faded = Color.Parse("#a5a6ad");
    public static readonly Color Warning = Color.Parse("#ff8d80");

    public static IBrush Brush(Color colour, double opacity = 1) => new SolidColorBrush(colour, opacity);

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static TextBlock Words(double size, Color colour, FontWeight weight = FontWeight.Normal) => new()
    {
        FontSize = size, Foreground = Brush(colour), FontWeight = weight, TextWrapping = TextWrapping.Wrap,
    };
}

// A button for a finger: nothing to hover, it only dims while held.
internal sealed class Tap : Button
{
    public Tap(object content, Action act, double height = 48, double corner = 24)
    {
        Content = content;
        MinHeight = height;
        Padding = new Thickness(0);
        CornerRadius = new CornerRadius(corner);
        Background = Brushes.Transparent;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
        Template = new FuncControlTemplate<Tap>((tap, _) => new Border
        {
            [!Border.BackgroundProperty] = tap[!BackgroundProperty],
            [!Border.CornerRadiusProperty] = tap[!CornerRadiusProperty],
            [!Border.PaddingProperty] = tap[!PaddingProperty],
            Child = new ContentPresenter
            {
                [!ContentPresenter.ContentProperty] = tap[!ContentProperty],
                [!ContentPresenter.ForegroundProperty] = tap[!ForegroundProperty],
                [!Layoutable.HorizontalAlignmentProperty] = tap[!HorizontalContentAlignmentProperty],
                [!Layoutable.VerticalAlignmentProperty] = tap[!VerticalContentAlignmentProperty],
            },
        });
        Click += (_, _) => act();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsPressedProperty)
                RenderTransform = IsPressed ? new ScaleTransform(0.97, 0.97) : null;
        };
    }

    protected override Type StyleKeyOverride => typeof(Tap);
}
