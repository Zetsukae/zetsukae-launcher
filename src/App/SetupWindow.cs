using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Zetsukae.Launcher;

public sealed class SetupWindow : Window
{
    private readonly SetupTask _task;
    private readonly string _program;
    private readonly Setup.Places _places;
    private readonly TextBlock _title = MainWindow.Words(21, Look.White, FontWeight.SemiBold);
    private readonly TextBlock _says = MainWindow.Words(13.5, Look.Faded);
    private readonly TextBlock _trouble = MainWindow.Words(12.5, Look.Warning);
    private readonly TextBox _folder;
    private readonly CheckBox _onDesktop = new() { Content = "Shortcut on the desktop", IsChecked = true };
    private readonly CheckBox _inMenu = new() { Content = "Shortcut in the Start menu", IsChecked = true };
    private readonly CheckBox _games = new() { IsChecked = false };
    private readonly StackPanel _asking, _buttons;
    private string? _installed;
    private bool _removed;

    public SetupWindow(SetupTask task, string program, Setup.Places places)
    {
        (_task, _program, _places) = (task, program, places);
        bool install = task == SetupTask.Install;
        Title = install ? "Zetsukae Launcher Setup" : "Uninstall Zetsukae Launcher";
        Width = 520;
        Height = install ? 440 : 300;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(Look.Picture("icon.png"));
        FontFamily = Look.Plain;
        SystemDecorations = SystemDecorations.None;
        Opened += (_, _) => MainWindow.RoundCorners(this);
        TransparencyLevelHint = new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None };
        Background = Brushes.Transparent;

        var name = MainWindow.Words(12.5, Look.Faded, FontWeight.SemiBold);
        name.Text = Title;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(22, 0, 0, 0);
        name.IsHitTestVisible = false;
        var grip = new Border { Background = Brushes.Transparent };
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };
        var close = MainWindow.Chrome("Close", true, Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var bar = new Panel { Height = MainWindow.Bar, VerticalAlignment = VerticalAlignment.Top, Children = { grip, name, close } };

        _title.Text = install ? "Install Zetsukae Launcher" : "Uninstall Zetsukae Launcher";
        _says.Text = install
            ? "Version " + App.Version + ". For this Windows account only: nothing asks for administrator rights."
            : "The launcher, its shortcuts and the shortcuts of your games are removed. Your saves, keys, play time "
              + "and achievements stay on this PC.";
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children =
            {
                new Image { Source = Look.Picture("icon.png"), Width = 60, Height = 60, VerticalAlignment = VerticalAlignment.Top },
                new StackPanel { Spacing = 5, Width = 380, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _says } },
            },
        };

        _folder = new TextBox
        {
            Text = Setup.DefaultFolder,
            FontSize = 13.5,
            Padding = new Thickness(12, 9),
            CornerRadius = new CornerRadius(10),
            Background = Look.Brush(Look.Black, 0.5),
            Foreground = Look.Brush(Look.White),
            BorderBrush = Look.Brush(Look.White, 0.18),
            BorderThickness = new Thickness(1),
        };
        Avalonia.Automation.AutomationProperties.SetName(_folder, "Install folder");
        var label = MainWindow.Words(12.5, Look.Faded);
        label.Text = "Install in";
        var (gameFolders, gameBytes) = install ? (new List<string>(), 0L) : Setup.InstalledGames(places.Home);
        _games.Content = $"Also delete the installed games ({gameFolders.Count} {(gameFolders.Count == 1 ? "game" : "games")}, {Size(gameBytes)})";
        _games.IsVisible = gameFolders.Count > 0;
        if (_games.IsVisible)
            Height += 40;
        foreach (CheckBox box in new[] { _onDesktop, _inMenu, _games })
        {
            box.Foreground = Look.Brush(Look.White);
            box.FontSize = 13.5;
        }
        _asking = new StackPanel
        {
            Spacing = 10,
            IsVisible = install,
            Children =
            {
                label, _folder,
                new Press("Choose another folder", ChooseFolder) { HorizontalAlignment = HorizontalAlignment.Left },
                MainWindow.Gap(2), _onDesktop, _inMenu,
            },
        };
        _buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
        Buttons(install ? new Press("Install", Install, PressKind.Primary) : new Press("Uninstall", Remove, PressKind.Primary),
            new Press("Cancel", Close));

        Content = new Panel
        {
            Children =
            {
                new Border { Background = Look.Brush(Look.Black, 0.82) },
                new StackPanel
                {
                    Margin = new Thickness(30, MainWindow.Bar + 14, 30, 24),
                    Spacing = 16,
                    Children = { head, _asking, _games, _trouble, _buttons },
                },
                bar,
            },
        };
        Closed += (_, _) =>
        {
            // This window is the exe being removed, so wait until it closes.
            if (_removed)
                Setup.RemoveSelfLater(_program);
        };
    }

    // For tests.
    public string TitleText => _title.Text ?? "";
    public string SaysText => _says.Text ?? "";
    public string TroubleText => _trouble.Text ?? "";
    public string FolderText { get => _folder.Text ?? ""; set => _folder.Text = value; }
    public bool AskingWhere => _asking.IsVisible;
    public string? Installed => _installed;

    public void Tick(bool desktop, bool menu) => (_onDesktop.IsChecked, _inMenu.IsChecked) = (desktop, menu);
    public bool OffersGames => _games.IsVisible;
    public void TickGames(bool delete) => _games.IsChecked = delete;

    private static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, bytes >> 20)} MB";

    private void Buttons(params Control[] shown)
    {
        _buttons.Children.Clear();
        _buttons.Children.AddRange(shown);
    }

    private async void ChooseFolder()
    {
        try
        {
            IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { Title = "Where to install " + Setup.Name, AllowMultiple = false });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
                _folder.Text = Path.Combine(path, Setup.Name);
        }
        catch (Exception problem)
        {
            _trouble.Text = "The folder could not be chosen: " + problem.Message;
        }
    }

    public async void Install() => await InstallAsync();

    public async Task InstallAsync()
    {
        string folder = (_folder.Text ?? "").Trim();
        bool desktop = _onDesktop.IsChecked == true, menu = _inMenu.IsChecked == true;
        _trouble.Text = "";
        _buttons.IsEnabled = false;
        // A running launcher locks the file, ask it to close.
        bool open = _places.Listed && SingleInstance.Send(SingleInstance.NameFor(App.Home()), new[] { Setup.QuitFlag });
        string? trouble = null;
        for (int tries = open ? 8 : 1; tries > 0; tries--)
        {
            if (open)
                await Task.Delay(350);
            trouble = await Task.Run(() => Setup.Install(_program, folder, desktop, menu, _places, App.Version));
            if (trouble is null || !trouble.StartsWith("The launcher is open"))
                break;
        }
        _buttons.IsEnabled = true;
        if (trouble is not null)
        {
            _trouble.Text = trouble;
            return;
        }
        _installed = Path.Combine(Path.GetFullPath(folder), Setup.Program);
        _asking.IsVisible = false;
        Height = 250;
        _title.Text = "Zetsukae Launcher is installed";
        _says.Text = "It is in " + Path.GetFullPath(folder) + ". You can delete this setup file now. To remove the "
            + "launcher later, use Installed apps in the Windows settings.";
        Buttons(new Press("Open the launcher", Open, PressKind.Primary), new Press("Close", Close));
    }

    private void Open()
    {
        try
        {
            if (_installed is not null)
                Process.Start(new ProcessStartInfo(_installed) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(_installed)! })?.Dispose();
            Close();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            _trouble.Text = "The launcher could not be started: " + error.Message;
        }
    }

    public async void Remove()
    {
        string folder = Path.GetDirectoryName(_program) ?? "";
        _buttons.IsEnabled = false;
        if (_places.Listed)
            SingleInstance.Send(SingleInstance.NameFor(App.Home()), new[] { Setup.QuitFlag });
        bool games = _games.IsVisible && _games.IsChecked == true;
        int left = await Task.Run(() => Setup.Remove(folder, _places, _program, games));
        _buttons.IsEnabled = true;
        _removed = true;
        _games.IsVisible = false;
        _title.Text = "Zetsukae Launcher was removed";
        _says.Text = "Its file goes a few seconds after this window closes. "
            + (!games ? "Your games, saves and keys are still on this PC."
               : left > 0 ? $"{left} {(left == 1 ? "game was" : "games were")} in use and stayed. Close {(left == 1 ? "it" : "them")} and delete the folder by hand."
               : "Your games were deleted. Saves and keys are still on this PC.");
        Buttons(new Press("Close", Close, PressKind.Primary));
    }
}
