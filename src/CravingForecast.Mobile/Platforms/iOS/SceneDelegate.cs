using Foundation;

namespace CravingForecast.Mobile;

/// <summary>Xcode 27 builds must use scenes; without this (and its entry in Info.plist) the app closes right after launch.</summary>
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
}
