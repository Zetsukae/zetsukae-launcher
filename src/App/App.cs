using System.Text.Json;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

public sealed class App : Application
{
    public static string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    // Set when running as installer or uninstaller.
    public static SetupTask? SetupAs { get; set; }

    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime setup && SetupAs is { } task)
            setup.MainWindow = new SetupWindow(task, Environment.ProcessPath ?? "", Setup.Places.Real);
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var shelf = Shelf.Open(Service(), Home());
            SelfUpdate? update = Update(shelf);
            var window = new MainWindow(shelf, update);
            if (desktop.Args?.Contains(SelfUpdate.StillOldFlag) == true)
                update?.SayStillOld();
            Follow(window, shelf, update, desktop.Args ?? Array.Empty<string>());
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    // Does what this launch and later ones ask for: --play and the other flags.
    public static void Follow(MainWindow window, Shelf shelf, SelfUpdate? update, string[] args)
    {
        Game? After(string[] given, string flag)
        {
            int at = Array.IndexOf(given, flag);
            return at >= 0 && at + 1 < given.Length ? shelf.Games.FirstOrDefault(game => game.Id == given[at + 1]) : null;
        }
        Game? Named(string[] given) => After(given, Shortcuts.PlayFlag);
        // A game whose licence did not hold: show it, but don't start it again.
        bool Refused(string[] given)
        {
            if (After(given, Ticket.RefusedFlag) is not { } game)
                return false;
            window.Refused(game);
            return true;
        }
        // A second launch forwards its arguments here.
        Program.Asked += later => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            // The installer asks us to close, but not during a download.
            if (later.Contains(Setup.QuitFlag) && !shelf.Games.Any(game => shelf.Of(game) is { Busy: true }))
            {
                window.Close();
                return;
            }
            window.ComeForward();
            if (Refused(later))
                return;
            if (Named(later) is { } game)
            {
                window.Choose(game);
                window.PlayIfReady(game);
            }
        });
        if (Named(args) is { } wanted)
            window.Choose(wanted);
        window.Opened += async (_, _) =>
        {
            // Don't retry right after a failed update.
            if (update is { Stage: UpdateStage.Quiet })
                _ = update.CheckAsync();
            // The window also opens when it comes back from the tray. What this launch asked for is done once.
            string[] asked = args;
            args = [];
            await shelf.StartAsync();
            if (Refused(asked))
                return;
            if (Named(asked) is { } game)
            {
                window.Choose(game);
                window.PlayIfReady(game);
            }
        };
    }

    // Only real single-file builds update themselves, not dev or test builds or builds without a server.
    // The Flatpak only shows a notice.
    private static SelfUpdate? Update(Shelf shelf)
    {
#pragma warning disable IL3000   // empty in single-file builds
        bool oneFile = typeof(App).Assembly.Location.Length == 0;
#pragma warning restore IL3000
        if (!(oneFile || Platform.Sandboxed) || shelf.TestMode || !shelf.HasServer || Environment.ProcessPath is not { } program)
            return null;
        return new SelfUpdate(SelfUpdate.Client(Version), Version, Path.Combine(shelf.Home, "update"), program,
            SelfUpdate.FileFor(Platform.Os, System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture));
    }

    public static string Home()
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("ZETSUKAE_HOME") is { Length: > 0 } apart)
            return apart;
#endif
        string data = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(data, "ZetsukaeLauncher");
    }

    // Only debug builds can change the server. Otherwise anyone could point a release at a fake one.
    public static ServiceInfo Service()
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("ZETSUKAE_SERVICE") is { Length: > 0 } file)
            return JsonSerializer.Deserialize(File.ReadAllText(file), Shapes.Default.ServiceInfo) ?? new ServiceInfo();
#endif
        using Stream built = typeof(App).Assembly.GetManifestResourceStream("service.json")!;
        return JsonSerializer.Deserialize(built, Shapes.Default.ServiceInfo) ?? new ServiceInfo();
    }
}
