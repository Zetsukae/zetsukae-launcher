using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

public sealed class MainWindow : Window
{
    internal const double Bar = 38;   // title bar height
    private const double Rail = 68;
    private const double ChromeWidth = 46;   // title bar button width
    private const double ButtonTop = 208;
    private static readonly Rect Glass = new(Rail + 24, ButtonTop + 56, 340, 296);   // info panel, max height

    private readonly Shelf _shelf;
    private readonly Dictionary<string, Bitmap?> _pictures = new();   // by hash
    private readonly List<(Game Game, Border Tile, Border Ring)> _tiles = new();
    private readonly StackPanel _rail = new() { Spacing = 12, Width = Rail, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, Bar + 14, 0, 0) };
    private readonly HashSet<LauncherController> _heard = new();
    private static readonly Game Nothing = new();
    private IReadOnlyList<Game>? _shown;
    private Game _game = Nothing;
    private readonly StackPanel _empty;
    private readonly Panel _page = new();   // buttons and info panel
    private bool _asked;   // the list was requested at least once
    private readonly TextBlock _emptyTitle = Words(22, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _emptyWords = Words(13.5, Look.Faded);
    private readonly Press _retry;
    private readonly TextBlock _name = Words(34, Look.White, FontWeight.SemiBold);   // instead of a missing logo

    private readonly Image _art = new() { Stretch = Stretch.UniformToFill };
    private readonly Image _frost = new() { Stretch = Stretch.UniformToFill, Effect = new BlurEffect { Radius = 9 } };
    private readonly Border _tint = new();
    private readonly Avalonia.Controls.Shapes.Path _solid = new() { Data = Drop };
    private Border _glass = null!;
    private readonly Image _logo = new() { MaxHeight = 92, MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private readonly TextBlock _about = Words(14, Look.White);
    private readonly Press _primary;
    private readonly Press _store, _key, _again, _open, _relocate, _uninstall;

    private readonly Press _dots;
    private readonly StackPanel _playTime = new() { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock _playWords = Words(13.5, Look.White);
    private readonly Trophies _trophies;
    private Border _infoPanel = null!;
    private TrayIcon? _tray;
    private ConsoleWindow? _console;
    private readonly Panel _menuLayer;
    private readonly StackPanel _menu = new() { Spacing = 2 };

    private readonly Image _haze = new() { Stretch = Stretch.UniformToFill, Effect = new BlurEffect { Radius = 64 } };
    private readonly TextBlock _release = Words(12.5, Look.White), _version = Words(12.5, Look.White), _price = Words(12.5, Look.White), _systems = Words(12.5, Look.White), _size = Words(12.5, Look.White);
    private readonly Dictionary<string, long?> _sizes = new();   // install sizes, null while counting
    private Border _tinted = null!;
    private readonly List<(TextBlock Label, TextBlock Fact)> _labels = new();

    private readonly Border _removeSheet;
    private readonly TextBlock _removeTitle = Words(18, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _removeWords = Words(13, Look.Faded);

    private readonly Border _account = new() { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1.5) };
    private readonly TextBlock _initial = Words(15, Look.Black, FontWeight.SemiBold);
    private readonly Canvas _nobody = new() { Width = 18, Height = 18 };
    private readonly Border _face = new() { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), ClipToBounds = true };
    private string? _faceOf;
    private readonly Border _accountSheet;
    private readonly TextBlock _accountWords = Words(13, Look.Faded);
    private readonly Press _signOut, _signInHere;
    private readonly TextBox _passBox;
    private readonly TextBlock _passSaid = Words(12.5, Look.Faded);

    private readonly Border _installSheet;
    private readonly TextBlock _installTitle = Words(18, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _installTrouble = Words(12.5, Look.Warning);
    private readonly TextBox _folderBox;
    private readonly TextBlock _folderLabel = Words(12.5, Look.Faded);
    private readonly Press _install;
    private bool _moving;   // install sheet is used to move the game
    private readonly CheckBox _onDesktop = new() { Content = "Shortcut on the desktop", IsChecked = true };
    private readonly CheckBox _inMenu = new() { Content = "Shortcut in the " + Shortcuts.MenuName, IsChecked = true };
    private readonly TextBlock _status = Words(12.5, Look.Faded);
    private readonly Border _bar = new() { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _track;
    private readonly TextBlock _mode = Words(11.5, Look.Faded);

    private readonly SelfUpdate? _update;
    private readonly TextBlock _updateWords = Words(11.5, Look.Faded);
    private readonly Press _updatePress;

    private readonly Border _keySheet;
    private readonly TextBlock _keyTitle = Words(18, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _keyTrouble = Words(12.5, Look.Warning);
    private readonly TextBlock _keyEnds = Words(13.5, Look.White);
    private readonly TextBox _keyBox;
    private readonly Press _verify, _remove;
    private string _said = "";

    public MainWindow(Shelf shelf, SelfUpdate? update = null)
    {
        _update = update;
        _shelf = shelf;
        Title = "Zetsukae Launcher";
        Width = 1000;
        Height = 580;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(Look.Picture("icon.png"));
        FontFamily = Look.Plain;
        // Custom title bar. Windows 11 rounds the corners, see RoundCorners.
        SystemDecorations = SystemDecorations.None;
        Opened += (_, _) => RoundCorners(this);
        Background = Brushes.Transparent;

        // Background
        Border tint = _tint;
        _art.OpacityMask = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.16), new GradientStop(Color.FromArgb(70, 0, 0, 0), 0.46),
                new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.82),
            },
        };

        // Title bar
        var name = Words(12.5, Look.Faded, FontWeight.SemiBold);
        name.Text = "Zetsukae Launcher";
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(22, 0, 0, 0);
        _mode.VerticalAlignment = VerticalAlignment.Center;
        _mode.Margin = new Thickness(14, 0, 0, 0);
        _updateWords.VerticalAlignment = VerticalAlignment.Center;
        _updateWords.Margin = new Thickness(14, 0, 0, 0);
        _updateWords.IsHitTestVisible = name.IsHitTestVisible = _mode.IsHitTestVisible = false;
        _updatePress = new Press("", PressUpdate) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        // Blurred copy of the background behind the buttons, so they stay readable on bright pictures.
        Canvas.SetRight(_frost, 0);
        Canvas.SetTop(_frost, 0);
        (_frost.Width, _frost.Height) = (Width, Height);
        var frost = new Border
        {
            Width = 3 * ChromeWidth,
            Height = Bar,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(0, 0, 0, 10),
            ClipToBounds = true,
            Child = new Canvas { Children = { _frost } },
        };
        var buttons = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Background = Look.Brush(Look.Black, 0.3),
            CornerRadius = new CornerRadius(0, 0, 0, 10),
            ClipToBounds = true,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { GlassSwitch(), Chrome("Minimize", false, () => WindowState = WindowState.Minimized), Chrome("Close", true, Close) },
            },
        };
        SetTransparent(shelf.Transparent, keep: false);
        var grip = new Border { Background = Brushes.Transparent };
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };
        var bar = new Panel
        {
            Height = Bar,
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                grip,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { name, _mode, _updateWords, _updatePress } },
                buttons,
            },
        };

        // Shown instead of a game page
        _retry = new Press("Try again", () => _ = _shelf.ReloadAsync(), PressKind.Primary) { HorizontalAlignment = HorizontalAlignment.Left };
        _empty = new StackPanel
        {
            Spacing = 12,
            Width = 380,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Rail + 34, 0, 0, 0),
            Children = { _emptyTitle, _emptyWords, _retry },
        };
        (_name.MaxWidth, _name.HorizontalAlignment, _name.VerticalAlignment) = (400, HorizontalAlignment.Left, VerticalAlignment.Top);
        _name.Margin = new Thickness(Rail + 34, Bar + 30, 0, 0);

        // Game page
        _primary = new Press("Play", PressPrimary, PressKind.Primary) { HorizontalAlignment = HorizontalAlignment.Left };
        _store = new Press("Store page", () => OpenStore(), PressKind.Row);
        _key = new Press("Licence key", () => ShowKey(true), PressKind.Row);
        _again = new Press("Check for updates", () =>
        {
            // No licence yet: check if the account owns it now.
            if (_shelf.Of(_game) is { Stage: Stage.NeedsKey } && _shelf.SignedIn)
                Run(_ => _shelf.RecheckAsync());
            else
            {
                Run(c => c.CheckAsync());
                _ = _update?.CheckAsync();
            }
        }, PressKind.Row);
        _open = new Press("Open game folder", OpenFolder, PressKind.Row);
        _relocate = new Press("Change install folder", () => ShowInstall(true), PressKind.Row);
        _uninstall = new Press("Uninstall", () => ShowRemove(true), PressKind.Row);
        _track = new Border
        {
            Height = 3,
            Width = Glass.Width - 36,
            CornerRadius = new CornerRadius(2),
            Background = Look.Brush(Look.White, 0.16),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _bar,
        };
        _about.FontSize = 13.5;
        _about.LineHeight = 20;
        _about.Opacity = 0.92;
        _logo.VerticalAlignment = VerticalAlignment.Top;
        _logo.Margin = new Thickness(Rail + 34, Bar + 22, 0, 0);

        // "..." menu
        var sign = new Canvas { Width = 18, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int dot = 0; dot < 3; dot++)
            sign.Children.Add(new Ellipse { Width = 3.6, Height = 3.6, Fill = Look.Brush(Look.White, 0.92), [Canvas.LeftProperty] = dot * 7.2 });
        _dots = new Press("", () => ShowMenu(!_menuLayer!.IsVisible), PressKind.Round) { Child = sign };
        Avalonia.Automation.AutomationProperties.SetName(_dots, "More");
        ToolTip.SetTip(_dots, "More");
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(Rail + 34, ButtonTop, 0, 0),
            Children = { _primary, _dots, _playTime },
        };
        _playWords.VerticalAlignment = VerticalAlignment.Center;
        _playWords.Opacity = 0.92;
        _playTime.Children.Add(Clock());
        _playTime.Children.Add(_playWords);
        foreach (Press row in new[] { _again, _key, _store, _open, _relocate, _uninstall })
        {
            _menu.Children.Add(row);
            row.Chosen += () => ShowMenu(false);
        }
        var menu = new Border
        {
            Width = 216,
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(14),
            Background = Look.Brush(Look.Coal, 0.97),
            BorderBrush = Look.Brush(Look.White, 0.14),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = _menu,
        };
        actions.LayoutUpdated += (_, _) =>
        {
            var place = new Thickness(Rail + 34 + actions.Bounds.Width + 8, ButtonTop, 0, 0);
            if (menu.Margin != place)
                menu.Margin = place;
        };
        // Click outside closes it.
        var away = new Border { Background = Brushes.Transparent };
        away.PointerPressed += (_, _) => ShowMenu(false);
        _menuLayer = new Panel { IsVisible = false, Children = { away, menu } };
        KeyDown += (_, e) =>
        {
            if (!_menuLayer.IsVisible || e.Key is not (Key.Down or Key.Up))
                return;
            List<Press> rows = _menu.Children.OfType<Press>().Where(row => row.IsVisible && row.IsEnabled).ToList();
            int at = rows.FindIndex(row => row.IsFocused);
            if (rows.Count > 0)
                rows[e.Key == Key.Down ? (at + 1) % rows.Count : (Math.Max(at, 0) + rows.Count - 1) % rows.Count].Focus();
            e.Handled = true;
        };

        // Info panel. Same trick as the title bar, and the sharp picture is cut out behind it.
        _haze.OpacityMask = _art.OpacityMask;
        (_haze.Width, _haze.Height) = (Width, Height);
        Canvas.SetLeft(_haze, -Glass.X);
        Canvas.SetTop(_haze, -Glass.Y);
        var facts = new Grid { ColumnDefinitions = new ColumnDefinitions("76,*") };
        foreach ((string label, TextBlock fact) in new[] { ("Release", _release), ("Version", _version), ("Size", _size), ("Price", _price), ("Runs on", _systems) })
        {
            int row = facts.RowDefinitions.Count;
            facts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var says = Words(12.5, Look.Faded);
            says.Text = label;
            says.Margin = fact.Margin = new Thickness(0, 5, 0, 0);
            _labels.Add((says, fact));
            Grid.SetRow(says, row);
            Grid.SetRow(fact, row);
            Grid.SetColumn(fact, 1);
            facts.Children.Add(says);
            facts.Children.Add(fact);
        }
        var glass = new Border
        {
            Width = Glass.Width,
            MaxHeight = Glass.Height,
            Margin = new Thickness(Glass.X, Glass.Y, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(22),
            ClipToBounds = true,
            Child = new Panel
            {
                Children =
                {
                    new Canvas { Children = { _haze } },
                    (_tinted = new Border
                    {
                        BorderBrush = Look.Brush(Look.White, 0.09),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(22),
                    }),
                    new Panel
                    {
                        Margin = new Thickness(18, 15, 18, 16),
                        Children =
                        {
                            // Status last, so nothing above it moves during a download.
                            new StackPanel { Spacing = 10, Children = { _about, facts, _status, _track } },
                        },
                    },
                },
            },
        };

        _trophies = new Trophies(new Rect(Glass.Right + 16, Glass.Y, 340, Glass.Height), new Size(Width, Height), _art.OpacityMask);
        _infoPanel = glass;
        _page.Children.Add(actions);
        _page.Children.Add(glass);
        _page.Children.Add(_trophies);
        glass.SizeChanged += (_, _) => Cut();
        _trophies.SizeChanged += (_, _) => Cut();
        _trophies.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                Cut();
        };

        // Key sheet
        _keyBox = new TextBox
        {
            Watermark = "Key or download page address",
            MaxLength = 200,
            FontSize = 14,
            Padding = new Thickness(12, 9),
            CornerRadius = new CornerRadius(10),
            Background = Look.Brush(Look.Black, 0.5),
            Foreground = Look.Brush(Look.White),
            BorderBrush = Look.Brush(Look.White, 0.18),
            BorderThickness = new Thickness(1),
        };
        Avalonia.Automation.AutomationProperties.SetName(_keyBox, "Licence key");
        _keyBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            Verify();
        };
        _verify = new Press("Verify key", Verify, PressKind.Primary);
        _remove = new Press("Remove this key", () =>
        {
            _shelf.Of(_game)?.ForgetKey();
            ShowKey(false);
        });
        var keyHelp = Words(12.5, Look.Faded);
        keyHelp.Text = "The store gives you a key with the game. The whole address of your download page works too.";
        var sheet = new Border
        {
            Width = 420,
            Padding = new Thickness(24, 22),
            CornerRadius = new CornerRadius(16),
            Background = Look.Brush(Look.Coal, 0.96),
            BorderBrush = Look.Brush(Look.White, 0.14),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    _keyTitle, _keyEnds, keyHelp, _keyBox, _keyTrouble,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 18,
                        Children = { _verify, new Press("Cancel", () => ShowKey(false)), _remove },
                    },
                },
            },
        };
        _keySheet = new Border { Background = Look.Brush(Colors.Black, 0.5), Child = sheet, IsVisible = false };

        // Account button
        IBrush line = Look.Brush(Look.White, 0.8);
        _nobody.Children.Add(new Ellipse { Width = 8, Height = 8, Stroke = line, StrokeThickness = 1.4, [Canvas.LeftProperty] = 5.0, [Canvas.TopProperty] = 1.0 });
        _nobody.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M 1.5,17 C 1.5,12 5,10.8 9,10.8 C 13,10.8 16.5,12 16.5,17"), Stroke = line, StrokeThickness = 1.4 });
        _nobody.HorizontalAlignment = _initial.HorizontalAlignment = HorizontalAlignment.Center;
        _nobody.VerticalAlignment = _initial.VerticalAlignment = VerticalAlignment.Center;
        _face.Child = new Image { Stretch = Stretch.UniformToFill };
        _account.Child = new Panel { Children = { _nobody, _initial, _face } };
        var account = new Border
        {
            Width = Rail,
            Height = 50,
            Background = Brushes.Transparent,
            Focusable = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12),
            Child = _account,
            IsVisible = shelf.CanSignIn,
        };
        Avalonia.Automation.AutomationProperties.SetName(account, "itch.io account");
        account.PointerPressed += (_, _) => PressAccount();
        account.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
                PressAccount();
        };
        account.PointerEntered += (_, _) => _account.Opacity = 1;
        account.PointerExited += (_, _) => _account.Opacity = _shelf.SignedIn ? 1 : 0.7;

        var accountTitle = Words(18, Look.White, FontWeight.SemiBold);
        accountTitle.Text = "Account";
        _signInHere = new Press("Sign in with itch.io", () =>
        {
            ShowAccount(false);
            SignIn(then: null);
        }, PressKind.Primary);
        _passBox = new TextBox
        {
            FontSize = 13.5,
            Padding = new Thickness(12, 9),
            CornerRadius = new CornerRadius(10),
            Background = Look.Brush(Look.Black, 0.5),
            Foreground = Look.Brush(Look.White),
            BorderBrush = Look.Brush(Look.White, 0.18),
            BorderThickness = new Thickness(1),
            Watermark = "TEST-XXXXX-XXXXX-XXXXX",
        };
        Avalonia.Automation.AutomationProperties.SetName(_passBox, "Key");
        _passBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                UseKey();
        };
        var passLabel = Words(12.5, Look.Faded);
        passLabel.Text = "Were you given a key? Paste it here.";
        _signOut = new Press("Sign out on this computer", () =>
        {
            _shelf.SignOut();
            ShowAccount(false);
        });
        var version = Words(11.5, Look.Faded);
        version.Text = "Version " + App.Version;
        version.HorizontalAlignment = HorizontalAlignment.Right;
        version.VerticalAlignment = VerticalAlignment.Center;
        _accountSheet = new Border
        {
            Background = Look.Brush(Colors.Black, 0.5),
            IsVisible = false,
            Child = new Border
            {
                Width = 400,
                Padding = new Thickness(24, 22),
                CornerRadius = new CornerRadius(16),
                Background = Look.Brush(Look.Coal, 0.96),
                BorderBrush = Look.Brush(Look.White, 0.14),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Spacing = 12,
                    Children =
                    {
                        accountTitle, _accountWords,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 18,
                            Children = { _signInHere, _signOut },
                        },
                        Gap(4), passLabel, _passBox, _passSaid,
                        new Panel
                        {
                            Children =
                            {
                                new StackPanel
                                {
                                    Orientation = Orientation.Horizontal,
                                    Spacing = 18,
                                    HorizontalAlignment = HorizontalAlignment.Left,
                                    Children = { new Press("Use key", UseKey), new Press("Close", () => ShowAccount(false)) },
                                },
                                version,
                            },
                        },
                    },
                },
            },
        };
        // Install sheet
        _folderBox = new TextBox
        {
            FontSize = 13.5,
            Padding = new Thickness(12, 9),
            CornerRadius = new CornerRadius(10),
            Background = Look.Brush(Look.Black, 0.5),
            Foreground = Look.Brush(Look.White),
            BorderBrush = Look.Brush(Look.White, 0.18),
            BorderThickness = new Thickness(1),
            // Flatpak: other folders are lost when the sandbox closes.
            IsReadOnly = Platform.Sandboxed,
        };
        Avalonia.Automation.AutomationProperties.SetName(_folderBox, "Install folder");
        _install = new Press("Install", ConfirmInstall, PressKind.Primary);
        foreach (CheckBox box in new[] { _onDesktop, _inMenu })
        {
            box.Foreground = Look.Brush(Look.White);
            box.FontSize = 13.5;
            box.IsVisible = Shortcuts.Offered;
        }
        _installSheet = new Border
        {
            Background = Look.Brush(Colors.Black, 0.5),
            IsVisible = false,
            Child = new Border
            {
                Width = 480,
                Padding = new Thickness(24, 22),
                CornerRadius = new CornerRadius(16),
                Background = Look.Brush(Look.Coal, 0.96),
                BorderBrush = Look.Brush(Look.White, 0.14),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        _installTitle, _folderLabel, _folderBox,
                        new Press("Choose another folder", ChooseFolder) { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = !Platform.Sandboxed },
                        Gap(2), _onDesktop, _inMenu, _installTrouble,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 18,
                            Children = { _install, new Press("Cancel", () => ShowInstall(false)) },
                        },
                    },
                },
            },
        };

        _removeSheet = new Border
        {
            Background = Look.Brush(Colors.Black, 0.5),
            IsVisible = false,
            Child = new Border
            {
                Width = 440,
                Padding = new Thickness(24, 22),
                CornerRadius = new CornerRadius(16),
                Background = Look.Brush(Look.Coal, 0.96),
                BorderBrush = Look.Brush(Look.White, 0.14),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Spacing = 12,
                    Children =
                    {
                        _removeTitle, _removeWords,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 18,
                            Children = { new Press("Uninstall", ConfirmRemove, PressKind.Primary), new Press("Cancel", () => ShowRemove(false)) },
                        },
                    },
                },
            },
        };

        shelf.Changed += () =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                Refresh();
            else
                Dispatcher.UIThread.Post(Refresh);
        };

        Content = new Panel { Children = { tint, _art, frost, _rail, account, _logo, _name, _empty, _page, _menuLayer, _keySheet, _accountSheet, _installSheet, _removeSheet, bar } };

        if (update is not null)
            update.Changed += () =>
            {
                if (Dispatcher.UIThread.CheckAccess())
                    ShowUpdate();
                else
                    Dispatcher.UIThread.Post(ShowUpdate);
            };
        Closing += (_, _) =>
        {
            foreach (LauncherController controller in shelf.Managed)
            {
                controller.CountTime();
                controller.Cancel();
            }
            if (_tray is not null)
                _tray.IsVisible = false;
            _console?.Close();
        };
        Refresh();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    internal static void RoundCorners(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || window.TryGetPlatformHandle() is not { } handle)
            return;
        try
        {
            int round = 2;   // DWMWCP_ROUND
            DwmSetWindowAttribute(handle.Handle, 33, ref round, sizeof(int));
        }
        catch (Exception)
        {
            // Not supported, keep square corners.
        }
    }

    // For tests.
    public string UpdateText => _updateWords.IsVisible ? _updateWords.Text ?? "" : "";
    public string UpdateOffer => _updatePress.IsVisible && _updatePress.IsEnabled ? _updatePress.Text : "";

    private void ShowUpdate()
    {
        (string words, string offer) = _update?.Stage switch
        {
            UpdateStage.Downloading => ($"Downloading launcher {_update.Newer}: {Math.Floor(_update.Done * 100):0}%", ""),
            UpdateStage.Ready => ("Launcher " + _update.Newer + " is ready", "Restart to update"),
            UpdateStage.ByHand when Platform.Sandboxed => ("Launcher " + _update.Newer + " is out. Update it like your other Flatpak apps", ""),
            UpdateStage.ByHand => ("Launcher " + _update.Newer + " is out, but this one cannot write to its own folder", "Get it on zetsukae.com"),
            UpdateStage.Failed => (_update.Trouble, ""),
            _ => ("", ""),
        };
        _updateWords.Text = words;
        _updateWords.IsVisible = words.Length > 0;
        _updatePress.Text = offer;
        _updatePress.IsVisible = offer.Length > 0;
        // Not during a download or while a game is running.
        _updatePress.IsEnabled = _update?.Stage != UpdateStage.Ready
            || !(_shelf.SigningIn || _shelf.Managed.Any(controller => controller.Busy || controller.Stage == Stage.Running));
    }

    private async void PressUpdate() => await PressUpdateAsync();

    public async Task PressUpdateAsync()
    {
        if (_update is null)
            return;
        if (_update.Stage == UpdateStage.ByHand)
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://zetsukae.com/") { UseShellExecute = true })?.Dispose();
            }
            catch (Exception)
            {
                // The button text already has the address.
            }
        }
        else if (_updatePress.IsEnabled && await _update.HandOverAsync())
            Close();
    }

    public Game Chosen => _game;

    // For tests.
    public string PrimaryText => _primary.Text;

    // For tests.
    public string EmptyText => _empty.IsVisible ? _emptyTitle.Text + ". " + _emptyWords.Text : "";

    // For tests.
    public string AboutText => _about.Text ?? "";

    public void Choose(Game game)
    {
        if (!_shelf.Shows(game))
            return;
        _game = game;
        _said = "";
        ShowMenu(false);
        ShowKey(false);
        Refresh();
    }

    // For tests.
    public IReadOnlyList<string> MenuTexts => _menu.Children.OfType<Press>().Where(row => row.IsVisible && row.IsEnabled).Select(row => row.Text).ToList();

    // For tests.
    public string FactsText => string.Join(" | ", new[] { _release, _version, _size, _price, _systems }.Select(fact => fact.Text).Where(text => !string.IsNullOrEmpty(text)));

    public static string SizeText(long? bytes, string after) => bytes is not > 0 ? ""
        : (bytes >= 1000 * 1048576L ? $"{bytes / 1073741824.0:0.0} GB" : $"{Math.Max(1, bytes.Value / 1048576.0):0} MB") + after;

    // Counted in the background, null until it's done.
    private long? SizeOnDisk(LauncherController controller)
    {
        string folder = Installer.GameFolder(controller.InstallFolder);
        string of = folder + "|" + controller.Installed!.Version + "|" + controller.Installed.Sha256;
        if (_sizes.TryGetValue(of, out long? known))
            return known;
        _sizes[of] = null;
        Task.Run(() =>
        {
            long size = 0;
            try
            {
                size = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Leave the size out.
            }
            Dispatcher.UIThread.Post(() =>
            {
                _sizes[of] = size;
                Refresh();
            });
        });
        return null;
    }

    public void ShowMenu(bool shown) => _menuLayer.IsVisible = shown && _dots.IsVisible;

    private async void OpenFolder()
    {
        if (_shelf.Of(_game) is not { Installed: not null } controller)
            return;
        string folder = Installer.GameFolder(controller.InstallFolder);
        bool opened = false;
        try
        {
            opened = await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
        }
        catch (Exception)
        {
        }
        if (!opened)
            Say("The game is in " + folder);
    }

    // For tests.
    public bool AskingRemove => _removeSheet.IsVisible;

    public void ShowRemove(bool shown)
    {
        LauncherController? controller = _shelf.Of(_game);
        _removeSheet.IsVisible = shown && controller is { Installed: not null, Busy: false } && controller.Stage != Stage.Running;
        if (_removeSheet.IsVisible)
        {
            _removeTitle.Text = "Uninstall " + _game.Name + "?";
            _removeWords.Text = "The game's files are removed from " + controller!.InstallFolder + ", and so are its shortcuts. "
                + "Saved games it keeps elsewhere are not touched, and you can install it again at any time.";
        }
        Refresh();
    }

    public void ConfirmRemove()
    {
        Game game = _game;
        ShowRemove(false);
        if (_shelf.Of(game) is not { } controller)
            return;
        _said = "";
        controller.Uninstall();
        if (controller.Installed is null && Shortcuts.Offered)
        {
            Shortcuts.Remove(Shortcuts.DesktopFolder, game);
            Shortcuts.Remove(Shortcuts.MenuFolder, game);
        }
    }

    // For tests.
    public bool AskingWhere => _installSheet.IsVisible;

    public string FolderText => _folderBox.Text ?? "";

    public void ShowInstall(bool shown)
    {
        ShowMenu(false);
        LauncherController? controller = _shelf.Of(_game);
        _installSheet.IsVisible = shown && controller is not null;
        if (_installSheet.IsVisible)
        {
            _moving = controller!.Installed is not null;
            _installTitle.Text = (_moving ? "Move " : "Install ") + _game.Name;
            _folderLabel.Text = _moving ? "Move the game to" : "Install in";
            _install.Text = _moving ? "Move" : "Install";
            _onDesktop.IsVisible = _inMenu.IsVisible = Shortcuts.Offered && !_moving;
            _folderBox.Text = controller.InstallFolder;
            _installTrouble.Text = "";
        }
        Refresh();
    }

    private async void ChooseFolder()
    {
        try
        {
            IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { Title = (_moving ? "Where to move " : "Where to install ") + _game.Name, AllowMultiple = false });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
                _folderBox.Text = System.IO.Path.Combine(path, Shortcuts.FileName(_game.Name));
        }
        catch (Exception problem)
        {
            _installTrouble.Text = "The folder could not be chosen: " + problem.Message;
        }
    }

    private void ConfirmInstall()
    {
        if (_shelf.Of(_game) is not { Busy: false } controller)
            return;
        string typed = (_folderBox.Text ?? "").Trim();
        string folder;
        try
        {
            if (typed.Length == 0 || !System.IO.Path.IsPathFullyQualified(typed))
                throw new ArgumentException("not a whole path");
            folder = System.IO.Path.GetFullPath(typed);
            Directory.CreateDirectory(folder);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _installTrouble.Text = "That folder cannot be used. Give a whole path, such as " + controller.InstallFolder;
            return;
        }
        Game game = _game;
        if (_moving)
        {
            ShowInstall(false);
            Run(async moving =>
            {
                string before = moving.InstallFolder;
                await moving.MoveAsync(folder);
                // The shortcut icon comes from the game's exe, which just moved.
                if (moving.InstallFolder != before && Shortcuts.Offered)
                    foreach (string place in new[] { Shortcuts.DesktopFolder, Shortcuts.MenuFolder })
                        if (Shortcuts.Remove(place, game))
                            MakeShortcut(place, game, moving);
            });
            return;
        }
        bool desktop = Shortcuts.Offered && _onDesktop.IsChecked == true, menu = Shortcuts.Offered && _inMenu.IsChecked == true;
        controller.SetInstallFolder(folder);
        ShowInstall(false);
        Run(async installing =>
        {
            await installing.InstallAsync();
            if (installing.Installed is null || !(desktop || menu))
                return;
            var made = new List<string>();
            if (desktop && MakeShortcut(Shortcuts.DesktopFolder, game, installing) is not null)
                made.Add("the desktop");
            if (menu && MakeShortcut(Shortcuts.MenuFolder, game, installing) is not null)
                made.Add("the " + Shortcuts.MenuName);
            if (made.Count < (desktop ? 1 : 0) + (menu ? 1 : 0))
                Say("Installed, but a shortcut could not be made.");
        });
    }

    private string? MakeShortcut(string folder, Game game, LauncherController controller)
    {
        string launcher = Environment.ProcessPath ?? "";
        string icon;
        if (OperatingSystem.IsWindows())
            icon = System.IO.Path.Combine(Installer.GameFolder(controller.InstallFolder), controller.Installed!.Executable);
        else
        {
            icon = System.IO.Path.Combine(_shelf.Home, "icons", game.Id + ".png");
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(icon)!);
                if (_shelf.Picture(game.Icon) is { } picture)
                    File.Copy(picture, icon, overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        return Shortcuts.Make(folder, game, launcher, icon);
    }

    private void Announce(string id, IReadOnlyList<string> ids)
    {
        if (_shelf.Games.FirstOrDefault(game => game.Id == id) is not { } game)
            return;
        foreach (Achievement one in ids.Select(unlocked => game.Achievements.FirstOrDefault(known => known.Id == unlocked)).OfType<Achievement>())
            Toast.Show(game, one, Load(one.Icon), _shelf.Home);
        Refresh();
    }

    // 19 min, 2 h 5 min, 140 h
    internal static string PlayedText(long seconds)
    {
        long minutes = seconds / 60, hours = minutes / 60;
        return hours == 0 ? $"{minutes} min" : hours >= 100 || minutes % 60 == 0 ? $"{hours} h" : $"{hours} h {minutes % 60} min";
    }

    private static Control Clock()
    {
        IBrush ink = Look.Brush(Look.White, 0.92);
        return new Canvas
        {
            Width = 15,
            Height = 15,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Ellipse { Width = 15, Height = 15, Stroke = ink, StrokeThickness = 1.6 },
                new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M7.5,3.6 L7.5,7.7 L10.3,9.4"), Stroke = ink, StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round },
            },
        };
    }

    // The sharp background is cut out behind both glass panels, so only their blurred copy shows there.
    private void Cut()
    {
        var holes = new GeometryGroup();
        holes.Children.Add(new RectangleGeometry(new Rect(Glass.Position, _infoPanel.Bounds.Size), 22, 22));
        if (_trophies.IsVisible && _trophies.Bounds.Width > 0)
            holes.Children.Add(new RectangleGeometry(new Rect(_trophies.Margin.Left, _trophies.Margin.Top, _trophies.Bounds.Width, _trophies.Bounds.Height), 22, 22));
        _art.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, Width, Height)), holes);
    }

    // While a game runs. Brought back when it closes, from the tray icon, or by starting the launcher again.
    private void ToTray()
    {
        if (_tray is null)
        {
            var open = new NativeMenuItem("Open Zetsukae Launcher");
            open.Click += (_, _) => FromTray();
            var console = new NativeMenuItem("Open console");
            console.Click += (_, _) => OpenConsole();
            var quit = new NativeMenuItem("Quit");
            quit.Click += (_, _) => Close();
            _tray = new TrayIcon
            {
                Icon = new WindowIcon(Look.Picture("icon.png")),
                ToolTipText = "Zetsukae Launcher",
                Menu = new NativeMenu { Items = { open, console, quit } },
            };
            _tray.Clicked += (_, _) => FromTray();
            TrayIcon.SetIcons(Application.Current!, new TrayIcons { _tray });
        }
        _tray.IsVisible = true;
        ShowMenu(false);
        _trayWorks ??= Tray.Works();
        if (_trayWorks == true)
            Hide();
        else
            WindowState = WindowState.Minimized;
    }

    private bool? _trayWorks;

    public ConsoleWindow OpenConsole()
    {
        if (_console is null)
        {
            _console = new ConsoleWindow(new Commands(_shelf,
                (game, one) => Toast.Show(game, one, Load(one.Icon), _shelf.Home),
                () => Dispatcher.UIThread.Post(Refresh)));
            _console.Closed += (_, _) => _console = null;
            _console.Show();
        }
        _console.Activate();
        return _console;
    }

    private void FromTray()
    {
        if (_tray is not null)
            _tray.IsVisible = false;
        ComeForward();
    }

    public void ComeForward()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Show();
        // Activate() alone isn't enough on every OS.
        Topmost = true;
        Activate();
        Topmost = false;
    }

    public void Refused(Game game)
    {
        Choose(game);
        // Run first: it clears what was said.
        if (_shelf.Of(game) is { Busy: false, Stage: Stage.Idle })
            Run(controller => controller.CheckAsync());
        Say("The game could not confirm its licence and closed. If your key has ended, enter a new one under the account icon.");
    }

    public void PlayIfReady(Game game)
    {
        if (game.Id == _game.Id && _shelf.Of(game) is { Busy: false, Stage: Stage.Idle, Primary: Primary.Play })
            Run(c => c.PressAsync());
    }

    public void ShowAccount(bool shown)
    {
        _accountSheet.IsVisible = shown;
        if (shown)
        {
            _passBox.Text = "";
            _passSaid.Text = "";
        }
        Refresh();
    }

    private void PressAccount()
    {
        if (!_shelf.SigningIn)
            ShowAccount(true);
    }

    public string KeySaid => _passSaid.Text ?? "";

    public string KeyEndsShown => _keyEnds.IsVisible ? _keyEnds.Text ?? "" : "";

    public static string KeyEndsText(DateTimeOffset? ends, DateTimeOffset now)
    {
        if (ends is not { } end)
            return "";
        string day = end.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        TimeSpan left = end - now;
        string remaining = left <= TimeSpan.Zero ? "it has ended"
            // Round up, so a 30-day key says 30 on its first day.
            : left.TotalDays > 1 ? (int)Math.Ceiling(left.TotalDays) + " days left"
            : left.TotalHours > 1 ? (int)Math.Ceiling(left.TotalHours) + " hours left"
            : "less than an hour left";
        return "Your tester key works until " + day + ": " + remaining + ".";
    }

    public bool AskingAccount => _accountSheet.IsVisible;

    private async void UseKey() => await UseKeyAsync(_passBox.Text ?? "");

    public async Task UseKeyAsync(string typed)
    {
        _passSaid.Foreground = Look.Brush(Look.Faded);
        _passSaid.Text = "Checking the key...";
        try
        {
            (Game? opened, string said) = await _shelf.UseKeyAsync(typed);
            if (opened is null)
            {
                _passSaid.Foreground = Look.Brush(Look.Warning);
                _passSaid.Text = said;
                return;
            }
            ShowAccount(false);
            Choose(opened);
        }
        catch (Exception problem)
        {
            _passSaid.Foreground = Look.Brush(Look.Warning);
            _passSaid.Text = "That did not work: " + problem.Message;
        }
    }

    public void ShowKey(bool shown)
    {
        _keySheet.IsVisible = shown && _shelf.Of(_game) is not null;
        if (_keySheet.IsVisible)
        {
            _keyBox.Text = "";
            _keyBox.Focus();
        }
        Refresh();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && _menuLayer.IsVisible)
        {
            ShowMenu(false);
            e.Handled = true;
        }
        if (!e.Handled && e.Key == Key.Escape && (_keySheet.IsVisible || _accountSheet.IsVisible || _installSheet.IsVisible || _removeSheet.IsVisible))
        {
            ShowRemove(false);
            ShowKey(false);
            ShowAccount(false);
            ShowInstall(false);
            e.Handled = true;
        }
    }

    internal static TextBlock Words(double size, Color colour, FontWeight weight = FontWeight.Normal) => new()
    {
        FontSize = size,
        FontWeight = weight,
        Foreground = Look.Brush(colour),
        TextWrapping = TextWrapping.Wrap,
    };

    internal static Control Gap(double height) => new Border { Height = height };

    public bool Transparent { get; private set; } = true;

    // Falls back to a dark tint where blur isn't supported.
    public void SetTransparent(bool on, bool keep = true)
    {
        Transparent = on;
        TransparencyLevelHint = on
            ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None }
            : new[] { WindowTransparencyLevel.None };
        _tint.Background = Look.Brush(Look.Black, on ? 0.74 : 1);
        _solid.IsVisible = !on;
        ToolTip.SetTip(_glass, on ? "Transparency: on" : "Transparency: off");
        if (keep)
        {
            _shelf.Transparent = on;
            Refresh();   // updates the info panel's tint
        }
    }

    private static readonly Geometry Drop = Geometry.Parse("M5,0.6 C5,0.6 9.3,5.6 9.3,8.4 A4.3,4.3 0 1 1 0.7,8.4 C0.7,5.6 5,0.6 5,0.6 Z");

    private Control GlassSwitch()
    {
        var sign = new Canvas { Width = 10, Height = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        IBrush ink = Look.Brush(Look.White, 0.85);
        sign.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Drop, Stroke = ink, StrokeThickness = 1.2, StrokeJoin = PenLineJoin.Round });
        _solid.Fill = ink;
        sign.Children.Add(_solid);
        _glass = (Border)Chrome("Transparency", false, () => SetTransparent(!Transparent));
        _glass.Child = sign;
        return _glass;
    }

    internal static Control Chrome(string name, bool cross, Action act)
    {
        var sign = new Canvas { Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        IBrush ink = Look.Brush(Look.White, 0.85);
        if (cross)
        {
            sign.Children.Add(new Line { StartPoint = new Point(0, 0), EndPoint = new Point(10, 10), Stroke = ink, StrokeThickness = 1.2 });
            sign.Children.Add(new Line { StartPoint = new Point(10, 0), EndPoint = new Point(0, 10), Stroke = ink, StrokeThickness = 1.2 });
        }
        else
            sign.Children.Add(new Line { StartPoint = new Point(0, 5.5), EndPoint = new Point(10, 5.5), Stroke = ink, StrokeThickness = 1.2 });
        var button = new Border { Width = ChromeWidth, Height = Bar, Background = Brushes.Transparent, Focusable = true, Child = sign };
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        IBrush over = cross ? Look.Brush(Color.Parse("#e5484d"), 0.9) : Look.Brush(Look.White, 0.12);
        button.PointerEntered += (_, _) => button.Background = over;
        button.PointerExited += (_, _) => button.Background = Brushes.Transparent;
        button.GotFocus += (_, _) => button.Background = over;
        button.LostFocus += (_, _) => button.Background = Brushes.Transparent;
        button.PointerReleased += (_, e) =>
        {
            if (new Rect(button.Bounds.Size).Contains(e.GetPosition(button)))
                act();
        };
        button.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
                act();
        };
        return button;
    }

    private Control Tile(Game game)
    {
        var picture = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Look.Brush(Look.Edge),
            Child = Load(game.Icon) is { } icon ? new Image { Source = icon, Stretch = Stretch.UniformToFill }
                : new TextBlock { Text = game.Name[..Math.Min(1, game.Name.Length)], FontSize = 18, Foreground = Look.Brush(Look.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var ring = new Border
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var tile = new Border
        {
            Width = Rail,
            Height = 50,
            Background = Brushes.Transparent,
            Focusable = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Panel { Children = { ring, picture } },
        };
        ToolTip.SetTip(tile, game.Name);
        Avalonia.Automation.AutomationProperties.SetName(tile, game.Name);
        tile.PointerPressed += (_, _) => Choose(game);
        tile.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
                Choose(game);
        };
        tile.PointerEntered += (_, _) => picture.Opacity = 1;
        tile.PointerExited += (_, _) => picture.Opacity = game == _game ? 1 : 0.55;
        tile.GotFocus += (_, _) => picture.Opacity = 1;
        tile.LostFocus += (_, _) => picture.Opacity = game == _game ? 1 : 0.55;
        _tiles.Add((game, picture, ring));
        return tile;
    }

    private void PressPrimary()
    {
        LauncherController? controller = _shelf.Of(_game);
        if (controller is null)
        {
            OpenStore();
            return;
        }
        if (_shelf.SigningIn)
        {
            _shelf.CancelSignIn();
            return;
        }
        if (controller.Busy)
        {
            controller.Cancel();
            return;
        }
        if (controller.Stage == Stage.NeedsKey && _shelf.CanSignIn)
        {
            // The account might own it already, so sign in before opening the store.
            if (_shelf.SignedIn)
                BuyAsync();
            else
                SignIn(then: BuyAsync);
            return;
        }
        if (controller.Stage == Stage.NeedsKey)
        {
            if (!OpenStore())
                Say(_shelf.TestMode
                    ? "The store page is not open yet. This is a test build: choose Licence key and use a test key."
                    : "The store page is not open yet. If you already have a key, choose Licence key.");
            return;
        }
        if (controller.Primary == Primary.Nothing)
            Run(c => c.CheckAsync());
        else if (controller is { Primary: Primary.Install, Installed: null })
            ShowInstall(true);
        else
            Run(c => c.PressAsync());
    }

    // For tests.
    public void PressLarge() => PressPrimary();

    private bool OpenStore()
    {
        // Only open https links from our own catalogue.
        if (!Uri.TryCreate(_game.Store, UriKind.Absolute, out Uri? page) || page.Scheme != Uri.UriSchemeHttps)
            return false;
        try
        {
            Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true });
            Say("Opened " + _game.StoreName + " in your browser.");
        }
        catch (Exception)
        {
            Say("The browser could not be opened. The page is " + page.AbsoluteUri);
        }
        return true;
    }

    private async void SignIn(Action? then)
    {
        _said = "";
        try
        {
            string? trouble = await _shelf.SignInAsync(address =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            });
            if (trouble is not null)
                Say(trouble);
            else
                then?.Invoke();
        }
        catch (Exception problem)
        {
            Say("That did not work: " + problem.Message);
        }
    }

    private async void BuyAsync()
    {
        if (_shelf.Of(_game) is not { } controller)
            return;
        try
        {
            await _shelf.RecheckAsync();
            if (controller.Stage != Stage.NeedsKey)
                return;   // already owned
            if (OpenStore())
                Say("Opened " + _game.StoreName + ". When you have bought it there, choose \"I bought it\" in the menu beside the button.");
            else
                Say("The store page is not open yet.");
        }
        catch (Exception problem)
        {
            Say("That did not work: " + problem.Message);
        }
    }

    private void Verify()
    {
        if (_shelf.Of(_game) is not { Busy: false } controller || string.IsNullOrWhiteSpace(_keyBox.Text))
            return;
        string typed = _keyBox.Text!;
        Run(_ => controller.ActivateAsync(typed));
    }

    private async void Run(Func<LauncherController, Task> work)
    {
        if (_shelf.Of(_game) is not { } controller)
            return;
        _said = "";
        try
        {
            await work(controller);
        }
        catch (Exception problem)
        {
            Say("That did not work: " + problem.Message);
        }
    }

    private void Say(string words)
    {
        _said = words;
        Refresh();
    }

    private Bitmap? Load(string hash)
    {
        if (_pictures.TryGetValue(hash, out Bitmap? known) && known is not null)
            return known;
        Bitmap? picture = null;
        try
        {
            if (_shelf.Picture(hash) is { } file)
                picture = new Bitmap(file);
        }
        catch (Exception)
        {
            // Not a picture, the page works without it.
        }
        return _pictures[hash] = picture;
    }

    // Rebuilds the sidebar after the list of games changed.
    private void Restock()
    {
        _shown = _shelf.Games;
        _game = _shown.FirstOrDefault(game => game.Id == _game.Id) ?? Nothing;
        _tiles.Clear();
        _rail.Children.Clear();
        foreach (Game game in _shown)
            _rail.Children.Add(Tile(game));
        foreach (LauncherController controller in _shelf.Managed.Where(_heard.Add))
        {
            controller.Changed += () =>
            {
                if (Dispatcher.UIThread.CheckAccess())
                    Refresh();
                else
                    Dispatcher.UIThread.Post(Refresh);
            };
            controller.Accepted += () => Dispatcher.UIThread.Post(() => ShowKey(false));
            controller.HideRequested += () => Dispatcher.UIThread.Post(ToTray);
            controller.ShowRequested += () => Dispatcher.UIThread.Post(FromTray);
            controller.Unlocked += ids => Dispatcher.UIThread.Post(() => Announce(controller.Game, ids));
        }
    }

    private void Refresh()
    {
        if (!ReferenceEquals(_shown, _shelf.Games))
            Restock();
        // After signing out, a hidden game can't stay selected.
        if (_game == Nothing || !_shelf.Shows(_game))
            _game = _shelf.Games.FirstOrDefault(_shelf.Shows) ?? Nothing;
        Game game = _game;
        bool empty = game == Nothing;
        _page.IsVisible = !empty;
        _empty.IsVisible = empty;
        if (empty)
        {
            (_emptyTitle.Text, _emptyWords.Text) = !_shelf.HasServer ? ("No games here", "This build of the launcher is not connected to a server.")
                : _shelf.Trouble.Length > 0 ? ("No games yet", _shelf.Trouble)
                : _shelf.Loading || _shown?.Count == 0 && !_asked ? ("Getting the games", "This takes a moment the first time.")
                : ("No games yet", "There is nothing on the server at the moment.");
            _retry.IsVisible = _shelf.HasServer && _shelf.Trouble.Length > 0;
            _retry.IsEnabled = !_shelf.Loading;
            _menuLayer.IsVisible = false;
        }
        _asked |= _shelf.Loading;
        LauncherController? controller = _shelf.Of(game);
        Color accent = Color.Parse(game.Accent), ink = Color.Parse(game.Ink);
        _art.Source = _frost.Source = _haze.Source = Load(game.Background);
        _logo.Source = Load(game.Logo);
        _name.Text = game.Name;
        _name.IsVisible = !empty && _logo.Source is null;
        _about.Text = game.About;
        foreach ((Game of, Border tile, Border ring) in _tiles)
        {
            if (ring.Parent?.Parent is Control place)
                place.IsVisible = _shelf.Shows(of);
            tile.Opacity = of == game ? 1 : 0.55;
            ring.BorderBrush = of == game ? Look.Brush(Color.Parse(of.Accent)) : Brushes.Transparent;
        }

        _primary.Colours(accent, ink);
        _bar.Background = Look.Brush(accent);
        string status;
        bool trouble = false;
        double done = -1;
        if (controller is null)
        {
            _primary.Text = game.StoreAction ?? "Open " + game.StoreName;
            _primary.IsEnabled = game.Store.Length > 0;
            // The panel already shows the release date.
            status = game.Release.Length > 0 ? "" : (game.Soon ?? "Nothing to install yet") + ".";
        }
        else
        {
            (string text, bool can) = controller.Stage switch
            {
                Stage.NeedsKey => ("Buy for " + game.Price, true),
                Stage.Checking => ("Checking", false),
                Stage.Downloading or Stage.Installing => ("Cancel", true),
                Stage.Running => ("Running", false),
                _ => controller.Primary switch
                {
                    Primary.Install => ("Install", true),
                    Primary.Update => ("Update", true),
                    Primary.Play => ("Play", true),
                    _ => ("Check again", true),
                },
            };
            if (controller.Moving)
                (text, can) = ("Moving", false);
            _primary.Text = text;
            _primary.IsEnabled = can;
            status = controller.Status;
            trouble = controller.Trouble;
            if (controller.Stage == Stage.NeedsKey && status.Length == 0)
                status = !_shelf.CanSignIn ? "Buy it in the store, then give the launcher the key that comes with it."
                    : _shelf.SignedIn ? "Buy it on itch.io with the account you are signed in with."
                    : "Sign in with itch.io to buy it, or to play it if you already own it.";
            if (controller.Stage == Stage.Downloading && controller.Progress is { Total: > 0 } progress)
            {
                done = Math.Clamp(progress.Received / (double)progress.Total, 0, 1);
                status = $"Downloading {progress.Received / 1048576.0:0} of {progress.Total / 1048576.0:0} MB, {progress.BytesPerSecond / 1048576.0:0.0} MB/s";
            }
            else if (controller.Stage == Stage.Installing && !controller.Moving)
                done = 1;
            if (controller.Stage is Stage.Idle && controller.Installed is { } installed && status.Length == 0)
                status = "Version " + installed.Version + " is installed.";
        }
        if (_said.Length > 0)
            (status, trouble) = (_said, false);
        if (_shelf.SigningIn)
        {
            (status, trouble) = ("Waiting for itch.io in your browser...", false);
            if (controller is { Free: false, Busy: false })
                (_primary.Text, _primary.IsEnabled) = ("Cancel", true);
        }
        _status.Text = status;
        // Give long errors more room, the full text is in the tooltip.
        _status.MaxLines = trouble ? 5 : 3;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(_status, status.Length > 110 ? status : null);
        _status.IsVisible = status.Length > 0;
        _status.Foreground = Look.Brush(trouble ? Look.Warning : Look.Faded);
        _track.IsVisible = done >= 0;
        _bar.Width = Math.Max(0, done) * _track.Width;

        _release.Text = game.Release;
        _version.Text = controller?.Installed is { } here
            ? here.Version + (controller.Primary == Primary.Update && controller.Manifest is { } newer && newer.Version != here.Version ? ", " + newer.Version + " is out" : "")
            : controller?.Offered is not null ? controller.Manifest!.Version : "";
        _size.Text = trouble ? "" : controller is { Installed: not null } ? SizeText(SizeOnDisk(controller), "")
            : controller?.Offered is { } offer ? SizeText(offer.Size, " to download") : "";
        // Black on black is invisible, so use a lighter tint when transparency is off.
        _tinted.Background = Transparent ? Look.Brush(Look.Black, 0.42) : Look.Brush(Color.Parse("#24242c"), 0.78);
        _price.Text = trouble ? "" : game.Price;
        _systems.Text = trouble ? "" : game.Systems;
        foreach ((TextBlock label, TextBlock fact) in _labels)
            label.IsVisible = fact.IsVisible = !string.IsNullOrEmpty(fact.Text);
        _trophies.Show(game, controller?.Played.Record, Load(game.Background), _tinted.Background, Load);
        // Only for players who have the game: not before release, not before buying it.
        _trophies.IsVisible &= !empty && controller is not null && controller.Stage != Stage.NeedsKey;
        PlayRecord? played = controller?.Played.Record;
        _playTime.IsVisible = played is { Seconds: >= 60 };
        if (played is { Seconds: >= 60 })
        {
            _playWords.Text = PlayedText(played.Seconds);
            ToolTip.SetTip(_playTime, "Time played" + (played.LastPlayed is { } last
                ? ". Last played on " + last.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + "." : ""));
        }

        bool still = controller is { Busy: false } && controller.Stage != Stage.Running && !_shelf.SigningIn;
        bool unowned = controller is { Stage: Stage.NeedsKey };
        _store.IsVisible = controller is not null && game.Store.Length > 0;
        _open.IsVisible = _uninstall.IsVisible = controller is { Installed: not null };
        _relocate.IsVisible = _uninstall.IsVisible && !Platform.Sandboxed;
        _uninstall.IsEnabled = _relocate.IsEnabled = still;
        _again.IsVisible = controller is not null && (!unowned || _shelf.SignedIn);
        _again.Text = unowned ? "I bought it" : "Check for updates";
        // With itch.io sign-in, only show this if a key is already in use.
        _key.IsVisible = controller is { Free: false } && (!_shelf.CanSignIn || controller is { SignedIn: false, KeyHint.Length: > 0 });
        _key.Text = controller is { KeyHint.Length: > 0 } ? "Licence key " + controller.KeyHint : "I have a key";
        _key.IsEnabled = _again.IsEnabled = still;
        _dots.IsVisible = _menu.Children.Any(row => row.IsVisible);
        if (!_dots.IsVisible)
            _menuLayer.IsVisible = false;

        bool signedIn = _shelf.SignedIn;
        string who = _shelf.AccountName;
        string? picture = signedIn ? _shelf.AccountPicture : null;
        string? stamp = picture is null ? null : picture + File.GetLastWriteTimeUtc(picture).Ticks;
        if (stamp != _faceOf)
        {
            _faceOf = stamp;
            var shown = (Image)_face.Child!;
            (shown.Source as Bitmap)?.Dispose();
            shown.Source = null;
            if (picture is not null)
            {
                try
                {
                    using FileStream file = File.OpenRead(picture);
                    shown.Source = Bitmap.DecodeToWidth(file, 76);
                }
                catch (Exception)
                {
                    // Unreadable image, show the initial instead.
                }
            }
        }
        bool faced = ((Image)_face.Child!).Source is not null;
        _face.IsVisible = faced;
        _nobody.IsVisible = !signedIn;
        _initial.IsVisible = signedIn && !faced;
        _initial.Text = who.Length > 0 ? who[..1].ToUpperInvariant() : "i";
        _initial.Foreground = Look.Brush(ink);
        _account.Background = signedIn && !faced ? Look.Brush(accent) : Brushes.Transparent;
        _account.BorderBrush = signedIn ? Brushes.Transparent : Look.Brush(Look.White, 0.45);
        _account.BorderThickness = new Thickness(signedIn ? 0 : 1.5);
        _account.Opacity = signedIn ? 1 : 0.7;
        ToolTip.SetTip(_account, signedIn ? (who.Length > 0 ? "Signed in as " + who : "Signed in with itch.io") : "Account");
        _accountWords.Text = !signedIn ? "Not signed in. With your itch.io account, the games you bought there are yours here too."
            : (who.Length > 0 ? "Signed in as " + who + "." : "Signed in.")
                + " Each time the launcher starts, it asks itch.io which of the games this account owns and looks for new versions. Signing out keeps the games that are installed.";
        _signInHere.IsVisible = !signedIn && _shelf.CanSignIn;
        _signOut.IsVisible = signedIn;

        _mode.Text = _shelf.TestMode ? "Test build" : "";
        _mode.IsVisible = _mode.Text.Length > 0;
        ShowUpdate();
        _keyTitle.Text = "Licence key for " + game.Name;
        if (controller is not null && _keySheet.IsVisible)
        {
            _keyTrouble.Text = controller.Trouble ? controller.Status : _shelf.TestMode ? "Test build: use a test key." : "";
            _keyTrouble.Foreground = Look.Brush(controller.Trouble ? Look.Warning : Look.Faded);
            _verify.IsEnabled = !controller.Busy;
            _remove.IsVisible = controller.KeyHint.Length > 0;
            _keyEnds.Text = KeyEndsText(controller.KeyEnds, DateTimeOffset.Now);
            _keyEnds.IsVisible = _keyEnds.Text.Length > 0;
        }
    }
}
