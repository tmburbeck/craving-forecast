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

    /// <summary>How far along a movement is. The simulator's pictures can hold it still partway, in debug builds.</summary>
    public static double At(double share) => Held ?? share;
    public static bool Holding => Held is not null;

#if DEBUG
    public static double? Held { get; set; }
#else
    private static double? Held => null;
#endif
}
