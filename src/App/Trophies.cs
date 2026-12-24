using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

// The achievements of the chosen game, on glass beside the info panel.
// Hidden ones show a question mark until unlocked, or until the player asks to see the spoiler.
public sealed class Trophies : Border
{
    private const int PerRow = 7;
    private const double Cell = 43;

    private readonly Image _haze = new() { Stretch = Stretch.UniformToFill, Effect = new BlurEffect { Radius = 64 } };
    private readonly Border _tint = new() { BorderBrush = Look.Brush(Look.White, 0.09), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22) };
    private readonly TextBlock _count = MainWindow.Words(12.5, Look.Faded);
    private readonly Border _fill = new() { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly WrapPanel _grid = new() { ItemWidth = Cell, ItemHeight = Cell };
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _title = MainWindow.Words(13.5, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _about = MainWindow.Words(12.5, Look.Faded);
    private readonly Press _spoil;
    private readonly HashSet<string> _spoiled = new();   // per game, until the launcher closes
    private readonly double _inner;

    private Game _game = new();
    private PlayRecord? _record;
    private Func<string, Bitmap?> _load = _ => null;
    private Achievement? _chosen, _pointed;

    public Trophies(Rect place, Size window, IBrush mask)
    {
        Width = place.Width;
        MaxHeight = place.Height;
        Margin = new Thickness(place.X, place.Y, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        CornerRadius = new CornerRadius(22);
        ClipToBounds = true;
        _inner = place.Width - 36;

        _haze.OpacityMask = mask;
        (_haze.Width, _haze.Height) = (window.Width, window.Height);
        Canvas.SetLeft(_haze, -place.X);
        Canvas.SetTop(_haze, -place.Y);

        var heading = MainWindow.Words(13.5, Look.White, FontWeight.SemiBold);
        heading.Text = "Achievements";
        _count.HorizontalAlignment = HorizontalAlignment.Right;
        _count.VerticalAlignment = VerticalAlignment.Bottom;
        var track = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(2),
            Background = Look.Brush(Look.White, 0.12),
            Margin = new Thickness(0, 8, 0, 0),
        };
        var bar = new Panel { Children = { track, _fill } };
        bar.Margin = track.Margin;
        track.Margin = default;
        _fill.Width = 0;

        _scroll = new ScrollViewer
        {
            Content = _grid,
            MaxHeight = Cell * 3,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Margin = new Thickness(-4, 0, -4, 0),
        };
        _grid.Width = PerRow * Cell;

        _title.TextWrapping = _about.TextWrapping = TextWrapping.Wrap;
        _title.MaxLines = 1;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _about.MaxLines = 2;
        _about.TextTrimming = TextTrimming.CharacterEllipsis;
        _spoil = new Press("Show the spoiler", Spoil) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };

        Child = new Panel
        {
            Children =
            {
                new Canvas { Children = { _haze } },
                _tint,
                new StackPanel
                {
                    Margin = new Thickness(18, 15, 18, 16),
                    Spacing = 10,
                    Children =
                    {
                        new StackPanel { Children = { new Panel { Children = { heading, _count } }, bar } },
                        _scroll,
                        new StackPanel { MinHeight = 38, Children = { _title, _about, _spoil } },
                    },
                },
            },
        };
    }

    public void Show(Game game, PlayRecord? record, Bitmap? background, IBrush tint, Func<string, Bitmap?> load)
    {
        bool other = game.Id != _game.Id;
        (_game, _record, _load) = (game, record, load);
        _haze.Source = background;
        _tint.Background = tint;
        IsVisible = game.Achievements.Count > 0;
        if (!IsVisible)
            return;
        if (other)
        {
            _spoiled.Clear();
            (_chosen, _pointed) = (null, null);
            _scroll.Offset = default;
        }
        int got = game.Achievements.Count(Has);
        _count.Text = $"{got} of {game.Achievements.Count}";
        _fill.Background = Look.Brush(Color.Parse(game.Accent));
        _fill.Width = _inner * got / game.Achievements.Count;

        _grid.Children.Clear();
        foreach (Achievement one in game.Achievements)
            _grid.Children.Add(Tile(one));
        Describe();
    }

    private bool Has(Achievement one) => _record?.Unlocked.ContainsKey(one.Id) == true;

    private bool Secret(Achievement one) => one.Hidden && !Has(one) && !_spoiled.Contains(one.Id);

    private Control Tile(Achievement one)
    {
        bool has = Has(one), secret = Secret(one);
        Control face;
        if (secret)
        {
            var mark = MainWindow.Words(17, Look.Faded, FontWeight.SemiBold);
            mark.Text = "?";
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            face = mark;
        }
        else if (_load(has ? one.Icon : one.Locked.Length > 0 ? one.Locked : one.Icon) is { } picture)
            face = new Image { Source = picture, Stretch = Stretch.UniformToFill, Opacity = has || one.Locked.Length > 0 ? 1 : 0.32 };
        else
            face = Badge(has);

        var tile = new Border
        {
            Width = Cell - 6,
            Height = Cell - 6,
            CornerRadius = new CornerRadius(9),
            ClipToBounds = true,
            Background = Look.Brush(Look.Black, secret ? 0.55 : 0.35),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Ring(one),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face,
        };
        Avalonia.Automation.AutomationProperties.SetName(tile, secret ? "Hidden achievement" : one.Name + (has ? ", unlocked" : ", locked"));
        tile.PointerEntered += (_, _) => { _pointed = one; Describe(); };
        tile.PointerExited += (_, _) => { if (_pointed == one) _pointed = null; Describe(); };
        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                return;
            _chosen = _chosen == one ? null : one;
            Restyle();
            Describe();
        };
        return tile;
    }

    private IBrush Ring(Achievement one) => one == _chosen ? Look.Brush(Color.Parse(_game.Accent))
        : Has(one) ? Look.Brush(Look.White, 0.22) : Look.Brush(Look.White, 0.08);

    private void Restyle()
    {
        foreach ((Border tile, Achievement one) in _grid.Children.OfType<Border>().Zip(_game.Achievements))
            tile.BorderBrush = Ring(one);
    }

    // Plain star when the game has no pictures.
    private Control Badge(bool has) => new Avalonia.Controls.Shapes.Path
    {
        Data = Geometry.Parse("M12 1.5l3.1 6.6 7.2.9-5.3 5 1.4 7.1L12 17.6l-6.4 3.5L7 14 1.7 9l7.2-.9z"),
        Fill = has ? Look.Brush(Color.Parse(_game.Accent)) : Look.Brush(Look.White, 0.22),
        Stretch = Stretch.Uniform,
        Margin = new Thickness(9),
    };

    private void Describe()
    {
        Achievement? one = _pointed ?? _chosen;
        _spoil.IsVisible = false;
        if (one is null)
        {
            int left = _game.Achievements.Count(Secret);
            _title.Text = "";
            _title.IsVisible = false;
            _about.Text = left > 0 ? $"Point at one to read it. {left} {(left == 1 ? "is" : "are")} hidden to keep the story a surprise."
                : "Point at one to read it.";
            return;
        }
        _title.IsVisible = true;
        if (Secret(one))
        {
            _title.Text = "Hidden achievement";
            _about.Text = "Its name gives part of the story away.";
            _spoil.IsVisible = one == _chosen;
            if (!_spoil.IsVisible)
                _about.Text += " Click it to choose whether to see it.";
            return;
        }
        _title.Text = one.Name;
        string when = _record?.Unlocked.GetValueOrDefault(one.Id) is { } at && Has(one)
            ? " Unlocked on " + at.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + "."
            : "";
        _about.Text = one.About + when;
    }

    private void Spoil()
    {
        if (_chosen is null)
            return;
        _spoiled.Add(_chosen.Id);
        Show(_game, _record, _haze.Source as Bitmap, _tint.Background!, _load);
    }
}
