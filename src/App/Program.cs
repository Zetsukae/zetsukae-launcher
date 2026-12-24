using Avalonia;
using Zetsukae.Launcher.Core;

namespace Zetsukae.Launcher;

public static class Program
{
    // Arguments of a second launch.
    public static event Action<string[]>? Asked;

    [STAThread]
    public static void Main(string[] args)
    {
        // Started by the old version to finish an update.
        if (args is [SelfUpdate.FinishFlag, var installed, var number] && int.TryParse(number, out int old))
        {
            SelfUpdate.Finish(Environment.ProcessPath ?? "", installed, old, () => Setup.NoteVersion(installed, App.Version));
            return;
        }
        if (Setup.Asked(args, Environment.ProcessPath) is { } task)
        {
            App.SetupAs = task;
            Build().StartWithClassicDesktopLifetime(args);
            return;
        }
        string name = SingleInstance.NameFor(App.Home());
        if (SingleInstance.Send(name, args))
            return;
        if (!SingleInstance.Listen(name, later => Asked?.Invoke(later)) && SingleInstance.Send(name, args))
            return;   // lost the race to another instance
        Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect();
}
