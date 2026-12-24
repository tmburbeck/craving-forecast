namespace CravingForecast.Mobile.Services;

/// <summary>The clock and battery at the top of the phone: dark text on the app's light screens, light text on a night sky.</summary>
public static class SystemBars
{
    public static void UseDarkText(bool dark)
    {
#if IOS
#pragma warning disable CA1422 // Apple prefers asking each view controller, but MAUI creates those itself.
        UIKit.UIApplication.SharedApplication.SetStatusBarStyle(dark ? UIKit.UIStatusBarStyle.DarkContent : UIKit.UIStatusBarStyle.LightContent, false);
#pragma warning restore CA1422
#elif ANDROID
        if (Platform.CurrentActivity?.Window is { } window && AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
        {
            bars.AppearanceLightStatusBars = dark;
            bars.AppearanceLightNavigationBars = dark;
        }
#endif
    }
}
