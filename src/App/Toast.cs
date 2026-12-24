using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

// "Achievement unlocked", in the bottom right corner of the screen, over the game. It never takes the focus.
// Unlocks that arrive together are shown one after another.
public sealed class Toast : Window
{
    private const double Wide = 372, High = 96, Gap = 24;
    private static readonly Queue<(Game Game, Achievement One, Bitmap? Picture)> Waiting = new();
    private static bool _showing;

    // Last one shown, for the tests.
    public static string LastShown { get; private set; } = "";
    public static Window? Current { get; private set; }

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly PixelPoint _rest, _away;
    private DateTime _started;

    public static void Show(Game game, Achievement one, Bitmap? picture, string home)
    {
        Waiting.Enqueue((game, one, picture));
        if (!_showing)
            Next(home);
    }

    private static void Next(string home)
    {
        if (!Waiting.TryDequeue(out var shown))
        {
            _showing = false;
            return;
        }
        _showing = true;
        LastShown = shown.One.Name;
        var toast = new Toast(shown.Game, shown.One, shown.Picture);
        Current = toast;
        toast.Closed += (_, _) => Next(home);
        toast.Show();
        Chime.Play(home);
    }

    private Toast(Game game, Achievement one, Bitmap? picture)
    {
        Width = Wide;
        Height = High;
        CanResize = false;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        SystemDecorations = SystemDecorations.None;
        // Solid, with corners rounded by Windows 11 like the main window: real transparency left a dark square behind it.
        Background = Look.Brush(Look.Coal);
        FontFamily = Look.Plain;
        Title = "Achievement unlocked";
        IsHitTestVisible = false;

        Color accent = Color.Parse(game.Accent);
        Control face = picture is not null
            ? new Image { Source = picture, Stretch = Stretch.UniformToFill }
            : new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M12 1.5l3.1 6.6 7.2.9-5.3 5 1.4 7.1L12 17.6l-6.4 3.5L7 14 1.7 9l7.2-.9z"),
                Fill = Look.Brush(accent),
                Stretch = Stretch.Uniform,
                Margin = new Thickness(14),
            };
        var said = MainWindow.Words(11.5, accent, FontWeight.SemiBold);
        said.Text = "Achievement unlocked";
        var name = MainWindow.Words(15, Look.White, FontWeight.SemiBold);
        name.Text = one.Name;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var about = MainWindow.Words(12.5, Look.Faded);
        about.Text = one.About;
        about.TextWrapping = TextWrapping.Wrap;
        about.MaxLines = 2;
        about.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { said, name, about } };
        Grid.SetColumn(words, 1);

        Content = new Border
        {
            Padding = new Thickness(14),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("66,*"),
                ColumnSpacing = 14,
                Children =
                {
                    new Border
                    {
                        Width = 66,
                        Height = 66,
                        CornerRadius = new CornerRadius(11),
                        ClipToBounds = true,
                        Background = Look.Brush(Look.Black, 0.6),
                        BorderBrush = Look.Brush(accent, 0.8),
                        BorderThickness = new Thickness(1.5),
                        Child = face,
                    },
                    words,
                },
            },
        };

        // Bottom right of the main screen.
        Screen? screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        PixelRect area = screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        double scale = screen?.Scaling ?? 1;
        int wide = (int)(Wide * scale), high = (int)(High * scale), gap = (int)(Gap * scale);
        _rest = new PixelPoint(area.Right - wide - gap, area.Bottom - high - gap);
        _away = new PixelPoint(area.Right + 4, _rest.Y);
        Position = _away;
        Opacity = 0;

        Opened += (_, _) =>
        {
            Quietly(this);
            MainWindow.RoundCorners(this);
            _started = DateTime.UtcNow;
            _tick.Start();
        };
        _tick.Tick += (_, _) => Move();
    }

    // Slides in, waits, slides out.
    private void Move()
    {
        double seconds = (DateTime.UtcNow - _started).TotalSeconds;
        const double In = 0.32, Stay = 6, Out = 0.32;
        double shown = seconds < In ? Ease(seconds / In)
            : seconds < In + Stay ? 1
            : seconds < In + Stay + Out ? 1 - Ease((seconds - In - Stay) / Out)
            : -1;
        if (shown < 0)
        {
            _tick.Stop();
            Close();
            return;
        }
        Opacity = shown;
        Position = new PixelPoint((int)(_away.X + (_rest.X - _away.X) * shown), _rest.Y);
    }

    private static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);

    // On Windows: never activated, not in Alt+Tab, above the game.
    private static void Quietly(Window window)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { } handle)
            return;
        try
        {
            const int ExStyle = -20;
            const long NoActivate = 0x08000000, ToolWindow = 0x00000080, TopMost = 0x00000008;
            long style = (long)GetWindowLongPtr(handle.Handle, ExStyle);
            SetWindowLongPtr(handle.Handle, ExStyle, (IntPtr)(style | NoActivate | ToolWindow | TopMost));
            // HWND_TOPMOST, without moving, sizing or activating it.
            SetWindowPos(handle.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
        {
            // Then it is just a topmost window.
        }
    }
}
