using Android.App;
using Android.Content.PM;

// The platform classes are in the app's root namespace, as in the MAUI template: a namespace ending in Android would
// hide the Android bindings' own namespaces.
namespace BlazorA2UI.MauiSample;

/// <summary>
/// The Android activity that shows the app.
/// </summary>
[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
}
