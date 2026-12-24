namespace Zetsukae.Launcher.Mobile;

// Updated changes with every install, whoever did it.
public sealed record InstalledApp(string Version, long Updated);

public enum InstallEnd { Done, Stopped, Failed }

// What the launcher needs from the phone.
public interface IPhone
{
    InstalledApp? Installed(string package);

    // The player allows a launcher to install apps once, in the phone's settings.
    bool MayInstall { get; }
    void AskMayInstall();

    // The phone asks the player itself. Refuses a file that holds another app than the one named.
    Task<(InstallEnd End, string Why)> InstallAsync(string file, string package, CancellationToken cancel);

    bool Open(string package);
    void Uninstall(string package);
    void OpenPage(string address);

    // Mobile data and the like.
    bool Metered { get; }

    // The screen stays on, or the phone would cut a download short.
    void KeepAwake(bool on);
}
