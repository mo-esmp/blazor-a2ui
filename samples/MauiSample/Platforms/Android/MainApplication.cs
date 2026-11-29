using Android.App;
using Android.Runtime;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// The Android entry point.
/// </summary>
/// <param name="handle">The Java object's handle.</param>
/// <param name="ownership">Who owns the handle.</param>
[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
