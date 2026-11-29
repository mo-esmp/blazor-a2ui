using Foundation;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// The app delegate, which starts the MAUI app.
/// </summary>
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
