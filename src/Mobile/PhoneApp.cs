using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Simple;

namespace Zetsukae.Launcher.Mobile;

public sealed class PhoneApp : Application
{
    // Set by the Android part before the app starts.
    public static Func<PhoneView>? Start { get; set; }
    public static PhoneView? View { get; private set; }

    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime phone && Start is not null)
            phone.MainView = View = Start();
        base.OnFrameworkInitializationCompleted();
    }
}
