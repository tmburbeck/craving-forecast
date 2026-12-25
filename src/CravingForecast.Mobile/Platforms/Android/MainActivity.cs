using Android.App;
using Android.Content.PM;
using Android.OS;

namespace CravingForecast.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Platform.Intent.ActionAppAction], Categories = [Android.Content.Intent.CategoryDefault])] // the app icon's shortcut
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
#if DEBUG
        // android-launch-check.sh says which screen to open.
        if (Intent?.GetStringExtra("SALUS_SCREEN") is { } screen) System.Environment.SetEnvironmentVariable("SALUS_SCREEN", screen);
#endif
        base.OnCreate(savedInstanceState);
        CravingForecast.Mobile.Services.SystemBars.UseDarkText(true);
    }
}
