using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher.Mobile;

// Upright: picture on top, the game under it, the other games in reach of the thumb. On its side it looks like the desktop launcher.
public sealed class PhoneView : UserControl
{
    private readonly PhoneShelf _shelf;
    private readonly IPhone _phone;
    private readonly SelfUpdate? _update;
    private readonly string _own;
    private readonly Dictionary<string, Bitmap?> _pictures = new();
    private PhoneGame? _game;
    private Thickness _safe;
    private bool _wide, _updating;
    private Point? _touched;

    private readonly Image _art = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _shade = new();
    private readonly Grid _frame = new();
    private readonly ScrollViewer _page = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    private readonly StackPanel _column = new() { Spacing = 14, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Image _logo = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _name = Ink.Words(30, Ink.White, FontWeight.Bold);
    private readonly TextBlock _primaryWords = Ink.Words(17, Ink.White, FontWeight.SemiBold);
    private readonly Tap _primary;
    private readonly Border _bar = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _track;
    private readonly TextBlock _status = Ink.Words(14, Ink.Faded);
    private readonly TextBlock _about = Ink.Words(15, Ink.White);
    private readonly Grid _facts = new() { ColumnDefinitions = new ColumnDefinitions("84,*") };
    private readonly Border _panel;
    private readonly Tap _dots, _again, _store, _remove;
    private readonly TextBlock _storeWords = Ink.Words(16, Ink.White), _menuTitle = Ink.Words(20, Ink.White, FontWeight.SemiBold);
    private readonly Panel _menu;
    private readonly Border _menuCard;
    private readonly StackPanel _rail = new() { Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScrollViewer _railPlace = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    private readonly Border _news;
    private readonly TextBlock _newsWords = Ink.Words(14, Ink.White);
    private readonly Tap _newsPress;
    private readonly Panel _sheet;
    private readonly Border _card;
    private readonly TextBox _keyBox;
    private readonly TextBlock _keySaid = Ink.Words(14, Ink.Faded), _redeemWords = Ink.Words(16, Ink.Black, FontWeight.SemiBold);
    private readonly Tap _redeem;
    private readonly Tap _keyTap;
    private bool _redeeming;
    private const double KeySize = 44;

    public PhoneView(PhoneShelf shelf, IPhone phone, SelfUpdate? update, string ownPackage)
    {
        (_shelf, _phone, _update, _own) = (shelf, phone, update, ownPackage);
        Background = Ink.Brush(Ink.Black);
        // The picture goes under the phone's bars; Arrange keeps the rest clear of them.
        TopLevel.SetAutoSafeAreaPadding(this, false);
        _primary = new Tap(_primaryWords, Press, 56, 28) { HorizontalAlignment = HorizontalAlignment.Stretch };
        _track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ink.Brush(Ink.White, 0.16), Child = _bar };
        _about.LineHeight = 22;
        _panel = new Border
        {
            Background = Ink.Brush(Ink.Coal, 0.86), CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 16),
            Child = new StackPanel { Spacing = 10, Children = { _about, _facts } },
        };

        // "..." beside the button. Its menu opens at the bottom, near the thumb.
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        for (int dot = 0; dot < 3; dot++)
            dots.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Width = 5, Height = 5, Fill = Ink.Brush(Ink.White) });
        _dots = new Tap(dots, () => ShowMenu(true), 56, 28) { Width = 56, Margin = new Thickness(10, 0, 0, 0), Background = Ink.Brush(Ink.White, 0.14) };
        AutomationProperties.SetName(_dots, "More");
        DockPanel.SetDock(_dots, Dock.Right);
        _again = Row("Check for updates", () => _ = _game?.CheckAsync());
        _store = Row(_storeWords, () => _phone.OpenPage(_game?.Game.Store ?? ""));
        // Android asks the player itself before it removes anything.
        var removeWords = Ink.Words(16, Ink.White);
        removeWords.Text = "Uninstall";
        var removeSays = Ink.Words(13, Ink.Faded);
        removeSays.Text = "Also deletes its saves on this phone.";
        _remove = Row(new StackPanel { Children = { removeWords, removeSays } }, () => _game?.Uninstall());
        _menuCard = new Border
        {
            MaxWidth = 460, VerticalAlignment = VerticalAlignment.Bottom, Background = Ink.Brush(Ink.Coal), CornerRadius = new CornerRadius(24), Padding = new Thickness(20, 20, 20, 10),
            Child = new StackPanel { Spacing = 4, Children = { _menuTitle, _again, _store, _remove } },
        };
        var aside = new Border { Background = Ink.Brush(Ink.Black, 0.75) };
        aside.PointerPressed += (_, _) => ShowMenu(false);
        _menu = new Panel { IsVisible = false, Children = { aside, _menuCard } };

        foreach (Control one in new Control[] { _logo, _name, new DockPanel { Children = { _dots, _primary } }, _track, _status, _panel })
            _column.Children.Add(one);
        _page.Content = _column;
        _railPlace.Content = _rail;

        var newsPressWords = Ink.Words(14, Ink.Black, FontWeight.SemiBold);
        newsPressWords.Text = "Update";
        _newsPress = new Tap(newsPressWords, () => _ = UpdateAsync(), 44, 22) { Padding = new Thickness(18, 0), Background = Ink.Brush(Ink.White) };
        _newsWords.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_newsPress, Dock.Right);
        _news = new Border
        {
            IsVisible = false, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(22),
            Background = Ink.Brush(Ink.Coal, 0.95), Padding = new Thickness(18, 8, 8, 8),
            Child = new DockPanel { Children = { _newsPress, _newsWords } },
        };

        // Redeem a key. At the top, or the keyboard would cover it.
        _keyBox = new TextBox
        {
            Watermark = "TEST-XXXXX-XXXXX-XXXXX", FontSize = 16, MinHeight = 48, Padding = new Thickness(14, 0), MaxLength = Entitlements.LongestKey,
            VerticalContentAlignment = VerticalAlignment.Center, Foreground = Ink.Brush(Ink.White), CaretBrush = Ink.Brush(Ink.White),
            Background = Ink.Brush(Ink.Black), BorderBrush = Ink.Brush(Ink.White, 0.2), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
        };
        TextInputOptions.SetReturnKeyType(_keyBox, TextInputReturnKeyType.Done);
        TextInputOptions.SetShowSuggestions(_keyBox, false);
        TextInputOptions.SetAutoCapitalization(_keyBox, true);
        _keyBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                _ = RedeemAsync();
        };
        var keyTitle = Ink.Words(20, Ink.White, FontWeight.SemiBold);
        keyTitle.Text = "Redeem a key";
        var pasteWords = Ink.Words(15, Ink.White);
        pasteWords.Text = "Paste";
        var closeWords = Ink.Words(15, Ink.Faded);
        closeWords.Text = "Close";
        var paste = new Tap(pasteWords, () => _ = PasteAsync()) { Padding = new Thickness(18, 0), Background = Ink.Brush(Ink.White, 0.1), Margin = new Thickness(10, 0, 0, 0) };
        DockPanel.SetDock(paste, Dock.Right);
        _redeemWords.Text = "Redeem";
        _redeem = new Tap(_redeemWords, () => _ = RedeemAsync(), 52, 26) { Background = Ink.Brush(Ink.White), HorizontalAlignment = HorizontalAlignment.Stretch };
        _card = new Border
        {
            MaxWidth = 460, VerticalAlignment = VerticalAlignment.Top, Background = Ink.Brush(Ink.Coal), CornerRadius = new CornerRadius(24), Padding = new Thickness(20, 20, 20, 8),
            Child = new StackPanel
            {
                Spacing = 14,
                Children = { keyTitle, new DockPanel { Children = { paste, _keyBox } }, _keySaid, _redeem, new Tap(closeWords, () => ShowKey(false)) },
            },
        };
        var away = new Border { Background = Ink.Brush(Ink.Black, 0.75) };
        away.PointerPressed += (_, _) => ShowKey(false);
        _sheet = new Panel { IsVisible = false, Children = { away, _card } };
        // Alone in the corner, apart from the games. Small to look at, but as large to touch as the rest.
        _keyTap = new Tap(new Avalonia.Controls.Shapes.Path
        {
            // A key: ring, shaft, two teeth.
            Data = Geometry.Parse("M 1,7 A 5.5,5.5 0 1 1 12,7 A 5.5,5.5 0 1 1 1,7 M 12,7 L 24,7 M 20,7 L 20,11.5 M 24,7 L 24,11"),
            Stroke = Ink.Brush(Ink.Faded), StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, Stretch = Stretch.Uniform, Width = 18,
        }, () => ShowKey(true), KeySize) { Width = KeySize, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        AutomationProperties.SetName(_keyTap, "Redeem a key");

        _frame.Children.Add(_page);
        _frame.Children.Add(_railPlace);
        Content = new Panel { Children = { _art, _shade, _frame, _keyTap, _news, _menu, _sheet } };

        // Swipe sideways to the next game.
        AddHandler(PointerPressedEvent, (_, e) => _touched = e.GetPosition(this), RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_touched is not { } from)
                return;
            Vector went = e.GetPosition(this) - from;
            _touched = null;
            if (_sheet.IsVisible || _menu.IsVisible)
                return;
            if (Math.Abs(went.X) > 80 && Math.Abs(went.X) > 2 * Math.Abs(went.Y))
                Step(went.X < 0 ? 1 : -1);
        }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);

        SizeChanged += (_, _) => Arrange();
        _shelf.Changed += () => Dispatcher.UIThread.Post(Refresh);
        if (_update is not null)
            _update.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public PhoneGame? Chosen => _game;
    public string PrimaryText => _primaryWords.Text ?? "";
    public bool PrimaryEnabled => _primary.IsEnabled;
    public string StatusText => _status.Text ?? "";
    public bool OffersUpdate => _news.IsVisible;

    public bool OffersMenu => _dots.IsVisible;
    public bool ShowsMenu => _menu.IsVisible;
    public string MenuText => string.Join(", ", new[] { (_again, "Check for updates"), (_store, _storeWords.Text), (_remove, "Uninstall") }.Where(row => row.Item1.IsVisible).Select(row => row.Item2));

    public void ShowMenu(bool on) => _menu.IsVisible = on && _dots.IsVisible;

    private Tap Row(string words, Action act)
    {
        TextBlock says = Ink.Words(16, Ink.White);
        says.Text = words;
        return Row(says, act);
    }

    private Tap Row(Control content, Action act) => new(content, () =>
    {
        ShowMenu(false);
        act();
    }, 56, 14) { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };

    public bool AskingKey => _sheet.IsVisible;
    public string KeySaid => _keySaid.Text ?? "";

    public void ShowKey(bool on)
    {
        _sheet.IsVisible = on;
        if (!on)
            return;
        if (!_redeeming)
            Say("A key works here only if its game is on Android.", Ink.Faded);
        _keyBox.Focus();
    }

    private void Say(string what, Color colour) => (_keySaid.Text, _keySaid.Foreground) = (what, Ink.Brush(colour));

    private async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } board && await board.TryGetTextAsync() is { Length: > 0 } text)
            _keyBox.Text = text.Trim();
    }

    public async Task RedeemAsync(string? typed = null)
    {
        if (_redeeming)
            return;
        if (typed is not null)
            _keyBox.Text = typed;
        _redeeming = true;
        _redeem.IsEnabled = false;
        _redeemWords.Text = "Checking";
        try
        {
            (PhoneGame? game, string said) = await _shelf.RedeemAsync(_keyBox.Text ?? "");
            Say(said, game is null ? Ink.Warning : Ink.White);
            if (game is null)
                return;
            _keyBox.Text = "";
            Choose(game);
            game.Tell(said);
            ShowKey(false);
        }
        finally
        {
            _redeeming = false;
            _redeem.IsEnabled = true;
            _redeemWords.Text = "Redeem";
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this)?.InsetsManager is { } edges)
        {
            edges.DisplayEdgeToEdgePreference = true;
            _safe = edges.SafeAreaPadding;
            edges.SafeAreaChanged += (_, now) =>
            {
                _safe = now.SafeAreaPadding;
                Arrange();
            };
        }
        if (TopLevel.GetTopLevel(this) is { } top)
            top.BackRequested += (_, back) =>
            {
                if (!_sheet.IsVisible && !_menu.IsVisible)
                    return;
                ShowKey(false);
                ShowMenu(false);
                back.Handled = true;
            };
        Arrange();
        _ = StartAsync();
    }

    public async Task StartAsync()
    {
        await _shelf.StartAsync();
        // The launcher's own update waits for Wi-Fi, nobody asked for that download.
        if (_update is not null && !_phone.Metered)
            await _update.CheckAsync();
    }

    // The launcher is in front again.
    public void Back() => Dispatcher.UIThread.Post(_shelf.Look);

    public void Choose(PhoneGame game)
    {
        _game = game;
        _page.Offset = default;
        Refresh();
    }

    public void Step(int by)
    {
        int at = _shelf.Games.ToList().IndexOf(_game!) + by;
        if (_game is not null && at >= 0 && at < _shelf.Games.Count)
            Choose(_shelf.Games[at]);
    }

    public void Press()
    {
        if (_game is null)
            _ = StartAsync();
        else if (_game.Busy)
            _game.Cancel();
        else if (AsksKey(_game))
            ShowKey(true);
        else if (StoreFirst(_game))
            _phone.OpenPage(_game.Game.Store);
        else
            _ = _game.PressAsync();
    }

    private async Task UpdateAsync()
    {
        if (_update is not { ReadyFile.Length: > 0 } || _updating)
            return;
        if (!_phone.MayInstall)
        {
            _phone.AskMayInstall();
            return;
        }
        _updating = true;
        // On success Android closes the launcher before this returns.
        (InstallEnd end, string why) = await _phone.InstallAsync(_update.ReadyFile, _own, CancellationToken.None);
        _updating = false;
        if (end == InstallEnd.Failed)
            _newsWords.Text = why;
    }

    // Not out yet, but its store page is.
    private static bool StoreFirst(PhoneGame game) => game.Game.Soon is not null && game.Game.Store.Length > 0;

    private static bool AsksKey(PhoneGame game) => game.Game.Soon is null && game.NeedsKey;

    private Bitmap? Picture(string hash)
    {
        if (_pictures.TryGetValue(hash, out Bitmap? known))
            return known;
        if (_shelf.Picture(hash) is not { } file)
            return null;
        try
        {
            using FileStream from = File.OpenRead(file);
            return _pictures[hash] = new Bitmap(from);
        }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException)
        {
            return _pictures[hash] = null;
        }
    }

    private void Arrange()
    {
        (double w, double h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0)
            return;
        _wide = w > h;
        _frame.RowDefinitions = new RowDefinitions(_wide ? "*" : "*,Auto");
        _frame.ColumnDefinitions = new ColumnDefinitions(_wide ? "Auto,*" : "*");
        Grid.SetRow(_railPlace, _wide ? 0 : 1);
        Grid.SetColumn(_page, _wide ? 1 : 0);
        _rail.Orientation = _wide ? Orientation.Vertical : Orientation.Horizontal;
        _rail.Margin = _wide ? new Thickness(_safe.Left + 14, _safe.Top + 14, 14, _safe.Bottom + 14)
            : new Thickness(6, 10, 6, _safe.Bottom + 14);
        // The same room on both sides keeps the games in the middle, and a long row of them scrolls short of the key.
        _railPlace.Margin = _wide ? default : new Thickness(KeySize + 6, 0);
        _keyTap.Margin = new Thickness(0, 0, _safe.Right + 7, _safe.Bottom + (_wide ? 7 : 19));
        double side = 20, room = _wide ? h : h - 80 - _safe.Bottom;
        // A tablet held upright gets a column too, not lines across the whole screen.
        _column.Width = Math.Min(_wide ? 420 : 560, w - 2 * side - (_wide ? _safe.Left + _safe.Right + 90 + KeySize : 0));
        _column.HorizontalAlignment = _wide ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        // Upright, the game's picture keeps the top half; the rest scrolls.
        _column.Margin = new Thickness(side, _wide ? _safe.Top + 24 : room * 0.5, side, _wide ? _safe.Bottom + 24 : 8);
        _column.VerticalAlignment = _wide ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        _logo.MaxHeight = _wide ? Math.Min(96, h * 0.22) : 110;
        _logo.MaxWidth = _column.Width;
        _card.Margin = new Thickness(16 + _safe.Left, _safe.Top + (_wide ? 8 : 40), 16 + _safe.Right, 0);
        _menuCard.Margin = new Thickness(16 + _safe.Left, 0, 16 + _safe.Right, 16 + _safe.Bottom);
        _news.Margin = new Thickness(16 + _safe.Left, _safe.Top + 8, 16 + _safe.Right, 0);
        Dress();
    }

    private void Dress()
    {
        Bitmap? tall = _wide ? null : Picture(_game?.Game.Tall ?? "");
        _art.Source = tall ?? Picture(_game?.Game.Background ?? "");
        _art.VerticalAlignment = VerticalAlignment.Top;
        // Without an upright picture the wide one only fills the upper part.
        _art.Height = _wide || tall is not null ? Bounds.Height : Bounds.Height * 0.58;
        double end = _wide ? 0.72 : tall is not null ? 0.74 : 0.55, from = _wide ? 0.12 : tall is not null ? 0.3 : 0.22;
        _shade.Background = new LinearGradientBrush
        {
            StartPoint = _wide ? new RelativePoint(1, 0, RelativeUnit.Relative) : new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = _wide ? new RelativePoint(0, 0, RelativeUnit.Relative) : new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 11, 11, 14), from), new GradientStop(Color.FromArgb(150, 11, 11, 14), (from + end) / 2),
                new GradientStop(Color.FromArgb(_wide ? (byte)225 : (byte)255, 11, 11, 14), end),
            },
        };
    }

    private void Refresh()
    {
        if (_game is null || !_shelf.Games.Contains(_game))
            _game = _shelf.Games.FirstOrDefault(one => one.Game.Id == _game?.Game.Id) ?? _shelf.Games.FirstOrDefault();
        _news.IsVisible = _update is { Stage: UpdateStage.Ready };
        if (_update is { Stage: UpdateStage.Ready } && !_updating && _newsWords.Text is null or "")
            _newsWords.Text = $"Launcher {_update!.Newer} is ready.";
        foreach (Control one in new Control[] { _logo, _panel, _dots })
            one.IsVisible = _game is not null;
        Rail();
        if (_game is null)
        {
            Empty();
            ShowMenu(false);
            Dress();
            return;
        }

        Game game = _game.Game;
        Color accent = Paint(game.Accent, Ink.White), ink = Paint(game.Ink, Ink.Black);
        _logo.Source = Picture(game.Logo);
        _logo.IsVisible = _logo.Source is not null;
        AutomationProperties.SetName(_logo, game.Name);
        (_name.Text, _name.IsVisible) = (game.Name, _logo.Source is null);
        _about.Text = game.About;

        bool soon = game.Soon is not null, store = game.Store.Length > 0;
        (string text, bool can) = _game.Stage switch
        {
            PhoneStage.Checking => ("Checking", false),
            PhoneStage.Downloading => ("Stop", true),
            PhoneStage.Installing => ("Stop", true),
            _ => _game.Action switch
            {
                PhoneAction.Install => ("Install", true),
                PhoneAction.Update => ("Update", true),
                PhoneAction.Play => ("Play", true),
                PhoneAction.Look => ("Check again", true),
                _ => AsksKey(_game) ? ("Redeem a key", true) : soon ? (game.StoreAction ?? "Coming soon", store) : ("Not on Android", false),
            },
        };
        _primaryWords.Text = text;
        _primary.IsVisible = true;
        _primary.IsEnabled = can;
        _primary.Background = Ink.Brush(can ? accent : Ink.Mix(accent, Ink.Coal, 0.72));
        _primaryWords.Foreground = Ink.Brush(can ? ink : Ink.Faded);

        DownloadProgress? now = _game.Progress;
        _track.IsVisible = now is not null;
        _bar.Background = Ink.Brush(accent);
        if (now is not null)
            _bar.Width = Math.Clamp(now.Received / (double)Math.Max(1, now.Total), 0, 1) * _column.Width;
        _status.Text = now is not null ? $"{Size(now.Received)} of {Size(now.Total)}, {Size((long)now.BytesPerSecond)}/s" : _game.Status;
        _status.IsVisible = _status.Text.Length > 0;
        _status.Foreground = Ink.Brush(_game.Trouble ? Ink.Warning : Ink.Faded);

        Facts(("Release", game.Release), ("Version", _game.Installed is { } app && _game.Action != PhoneAction.Update ? _game.NewVersion.Length > 0 ? _game.NewVersion : app.Version : _game.NewVersion),
            ("Download", _game.Offered is { } build ? Size(build.Size) : ""), ("Price", game.Price), ("Runs on", game.Systems), ("Key ends", _game.Until?.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? ""));
        _storeWords.Text = game.StoreAction ?? "Open " + game.StoreName;
        _menuTitle.Text = game.Name;
        _again.IsVisible = !soon && !_game.NeedsKey;
        _store.IsVisible = store && !soon;
        _remove.IsVisible = _game.Installed is not null;
        _dots.IsVisible = _again.IsVisible || _store.IsVisible || _remove.IsVisible;
        // Nothing to change while it works on the game.
        _dots.IsEnabled = !_game.Busy;
        _dots.Opacity = _game.Busy ? 0.4 : 1;
        if (_game.Busy || !_dots.IsVisible)
            ShowMenu(false);
        Dress();
    }

    private void Empty()
    {
        _name.IsVisible = _status.IsVisible = true;
        _track.IsVisible = false;
        _status.Foreground = Ink.Brush(Ink.Faded);
        (_name.Text, _status.Text) = !_shelf.HasServer ? ("No games", "This build of the launcher has no server set.")
            : _shelf.Trouble.Length > 0 ? ("No games yet", _shelf.Trouble) : ("Loading", "Getting the games...");
        _primary.IsVisible = _primary.IsEnabled = _shelf.HasServer && !_shelf.Loading && _shelf.Trouble.Length > 0;
        _primaryWords.Text = "Try again";
        _primary.Background = Ink.Brush(Ink.White);
        _primaryWords.Foreground = Ink.Brush(Ink.Black);
    }

    private void Rail()
    {
        _railPlace.IsVisible = _keyTap.IsVisible = _shelf.Games.Count > 0;
        // Built once per list, so a finger never loses the icon under it.
        if (!_rail.Children.OfType<Tap>().Select(tap => tap.Tag).SequenceEqual(_shelf.Games))
        {
            _rail.Children.Clear();
            foreach (PhoneGame game in _shelf.Games)
            {
                var icon = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), ClipToBounds = true };
                var ring = new Border { Width = 54, Height = 54, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(2), Padding = new Thickness(3), Child = icon };
                var tap = new Tap(ring, () => Choose(game), 54, 17) { Tag = game };
                AutomationProperties.SetName(tap, game.Game.Name);
                _rail.Children.Add(tap);
            }
        }
        foreach (Tap tap in _rail.Children.OfType<Tap>())
        {
            var game = (PhoneGame)tap.Tag!;
            var ring = (Border)tap.Content!;
            var icon = (Border)ring.Child!;
            if (Picture(game.Game.Icon) is { } picture)
                icon.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            tap.Opacity = game == _game ? 1 : 0.55;
            ring.BorderBrush = game == _game ? Ink.Brush(Paint(game.Game.Accent, Ink.White)) : Brushes.Transparent;
        }
    }

    private void Facts(params (string Label, string Fact)[] all)
    {
        _facts.Children.Clear();
        _facts.RowDefinitions.Clear();
        foreach ((string label, string fact) in all.Where(one => one.Fact.Length > 0))
        {
            int row = _facts.RowDefinitions.Count;
            _facts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock says = Ink.Words(14, Ink.Faded), value = Ink.Words(14, Ink.White);
            (says.Text, value.Text) = (label, fact);
            says.Margin = value.Margin = new Thickness(0, 3);
            Grid.SetRow(says, row);
            Grid.SetRow(value, row);
            Grid.SetColumn(value, 1);
            _facts.Children.Add(says);
            _facts.Children.Add(value);
        }
    }

    private static Color Paint(string text, Color otherwise) => Color.TryParse(text, out Color colour) ? colour : otherwise;

    private static string Size(long bytes) => bytes >= 1_000_000_000 ? $"{bytes / 1e9:0.0} GB" : bytes >= 1_000_000 ? $"{bytes / 1e6:0} MB" : $"{bytes / 1e3:0} KB";
}
