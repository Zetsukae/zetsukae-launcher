using System.Text.Json;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using Zetsukae.Launcher.Core;
using Zetsukae.Launcher.Mobile;
using ServiceInfo = Zetsukae.Launcher.Core.ServiceInfo;

namespace Zetsukae.Launcher.Droid;

[Activity(MainLauncher = true, Exported = true, Theme = "@style/Launcher", LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public sealed class MainActivity : AvaloniaMainActivity<PhoneApp>
{
    // The app outlives its activity: the back button ends one, opening the launcher again makes another.
    private static Phone? _phone;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Stays the same when the launcher is installed again, so a key keeps knowing this phone. Only its hash is sent.
        Device.Machine = Android.Provider.Settings.Secure.GetString(ContentResolver, Android.Provider.Settings.Secure.AndroidId);
        if (_phone is null)
            _phone = new Phone(this);
        else
            _phone.Activity = this;
        base.OnCreate(savedInstanceState);
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        string home = FilesDir!.AbsolutePath, version = PackageManager!.GetPackageInfo(PackageName!, 0)!.VersionName ?? "0.0.0";
        PhoneApp.Start = () =>
        {
            Phone phone = _phone!;
            using Stream built = typeof(MainActivity).Assembly.GetManifestResourceStream("service.json")!;
            ServiceInfo service = JsonSerializer.Deserialize(built, Shapes.Default.ServiceInfo) ?? new ServiceInfo();
            var update = service.Server.Length == 0 ? null : new SelfUpdate(SelfUpdate.Client(version), version,
                Path.Combine(home, "update"), Path.Combine(home, "launcher"), "ZetsukaeLauncher.apk");
            return new PhoneView(new PhoneShelf(service, home, version, phone), phone, update, PackageName!);
        };
        return base.CustomizeAppBuilder(builder);
    }

    // The player may have installed or removed something meanwhile.
    protected override void OnResume()
    {
        base.OnResume();
        PhoneApp.View?.Back();
    }
}
