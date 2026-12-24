namespace CravingForecast.Mobile.Services;

/// <summary>Whether the phone is set to reduce movement. Everything still works without it; it just holds still.</summary>
public static class Motion
{
    public static bool Reduced =>
#if IOS
        UIKit.UIAccessibility.IsReduceMotionEnabled;
#elif ANDROID
        Android.Provider.Settings.Global.GetFloat(Platform.AppContext.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1) == 0;
#else
        false;
#endif
}
