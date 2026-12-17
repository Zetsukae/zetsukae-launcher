using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Zetsukae.Launcher;

public static class Look
{
    public static readonly Color Black = Color.Parse("#0b0b0e");   // window and sidebar
    public static readonly Color Coal = Color.Parse("#15151b");   // cards and panels
    public static readonly Color Edge = Color.Parse("#2a2a33");   // borders
    public static readonly Color White = Color.Parse("#f3f3f1");
    public static readonly Color Faded = Color.Parse("#a5a6ad");
    public static readonly Color Warning = Color.Parse("#ff8d80");

    public static readonly FontFamily Narrow = new("Bahnschrift SemiCondensed, Bahnschrift, Segoe UI, DejaVu Sans, sans-serif");
    public static readonly FontFamily Plain = new("Segoe UI, Inter, DejaVu Sans, sans-serif");

    public static IBrush Brush(Color colour, double opacity = 1) => new SolidColorBrush(colour, opacity);

    public static Bitmap Picture(string path) =>
        new(AssetLoader.Open(new Uri("avares://ZetsukaeLauncher/Assets/" + path)));
}
