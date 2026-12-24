using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net;
using Android.OS;
using Android.Provider;
using Android.Views;
using Zetsukae.Launcher.Mobile;
using Uri = Android.Net.Uri;

namespace Zetsukae.Launcher.Droid;

public sealed class Phone(Activity first) : IPhone
{
    public Activity Activity { get; set; } = first;

    private PackageManager Packages => Activity.PackageManager!;

    public InstalledApp? Installed(string package)
    {
        try
        {
            PackageInfo? info = Packages.GetPackageInfo(package, 0);
            return info is null ? null : new InstalledApp(info.VersionName ?? "", info.LastUpdateTime);
        }
        catch (PackageManager.NameNotFoundException)
        {
            return null;
        }
    }

    public bool MayInstall => Packages.CanRequestPackageInstalls();

    public void AskMayInstall() => Show(new Intent(Settings.ActionManageUnknownAppSources, Uri.Parse("package:" + Activity.PackageName)));

    public bool Open(string package) => Packages.GetLaunchIntentForPackage(package) is { } intent && Show(intent);

    public void Uninstall(string package) => Show(new Intent(Intent.ActionDelete, Uri.Parse("package:" + package)));

    public void OpenPage(string address)
    {
        if (address.StartsWith("https://", StringComparison.Ordinal))
            Show(new Intent(Intent.ActionView, Uri.Parse(address)));
    }

    public bool Metered => Activity.GetSystemService(Context.ConnectivityService) is not ConnectivityManager net || net.IsActiveNetworkMetered;

    public void KeepAwake(bool on) => Activity.RunOnUiThread(() =>
    {
        if (on)
            Activity.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        else
            Activity.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
    });

    public async Task<(InstallEnd End, string Why)> InstallAsync(string file, string package, CancellationToken cancel)
    {
        if (Packages.GetPackageArchiveInfo(file, 0)?.PackageName != package)
            return (InstallEnd.Failed, "The download is not the app it should be. It was not installed.");
        PackageInstaller installer = Packages.PackageInstaller;
        var wanted = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        wanted.SetAppPackageName(package);
        wanted.SetSize(new FileInfo(file).Length);
        // Updates of apps this launcher installed may go through without asking again.
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            wanted.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);

        int id = installer.CreateSession(wanted);
        Task<(InstallEnd, string)> answer = InstallAnswers.Of(id);
        try
        {
            using PackageInstaller.Session session = installer.OpenSession(id);
            await Task.Run(() =>
            {
                using Stream from = File.OpenRead(file), to = session.OpenWrite("app", 0, new FileInfo(file).Length);
                from.CopyTo(to, 1 << 16);
                to.Flush();
                session.Fsync(to);
            }, cancel);
            var back = new Intent(Activity, typeof(InstallAnswers));
            // Android fills in the result, so this one has to be mutable.
            PendingIntentFlags flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            session.Commit(PendingIntent.GetBroadcast(Activity, id, back, flags)!.IntentSender!);
        }
        catch (Exception error) when (error is Java.Lang.Exception or IOException or System.OperationCanceledException)
        {
            Abandon(installer, id);
            if (error is System.OperationCanceledException)
                throw;
            return (InstallEnd.Failed, "The phone could not take the download: " + error.Message);
        }
        using (cancel.Register(() => Abandon(installer, id)))
            return await answer.WaitAsync(cancel);
    }

    private static void Abandon(PackageInstaller installer, int id)
    {
        try
        {
            installer.AbandonSession(id);
        }
        catch (Java.Lang.Exception)
        {
            // Finished already.
        }
    }

    private bool Show(Intent intent)
    {
        try
        {
            Activity.StartActivity(intent);
            return true;
        }
        catch (ActivityNotFoundException)
        {
            return false;
        }
    }
}

// Android answers an install here, first with its question for the player, then with how it ended.
[BroadcastReceiver(Exported = false)]
public sealed class InstallAnswers : BroadcastReceiver
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<(InstallEnd, string)>> Waiting = new();

    public static Task<(InstallEnd, string)> Of(int session) =>
        Waiting.GetOrAdd(session, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;
        var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        if (status == PackageInstallStatus.PendingUserAction)
        {
#pragma warning disable CA1422   // The replacement needs Android 13.
            if (intent.GetParcelableExtra(Intent.ExtraIntent) is Intent question)
#pragma warning restore CA1422
                context.StartActivity(question.AddFlags(ActivityFlags.NewTask));
            return;
        }
        if (!Waiting.TryRemove(intent.GetIntExtra(PackageInstaller.ExtraSessionId, -1), out var waiting))
            return;
        waiting.TrySetResult(status switch
        {
            PackageInstallStatus.Success => (InstallEnd.Done, ""),
            PackageInstallStatus.FailureAborted => (InstallEnd.Stopped, ""),
            PackageInstallStatus.FailureConflict => (InstallEnd.Failed, "This app is installed from somewhere else already. Uninstall that one first. Its saves go with it."),
            PackageInstallStatus.FailureStorage => (InstallEnd.Failed, "There is not enough room on the phone."),
            PackageInstallStatus.FailureIncompatible => (InstallEnd.Failed, "This phone cannot run it."),
            PackageInstallStatus.FailureBlocked => (InstallEnd.Failed, "The phone blocked the installation."),
            _ => (InstallEnd.Failed, "The phone did not install it. " + intent.GetStringExtra(PackageInstaller.ExtraStatusMessage)),
        });
    }
}
