using Microsoft.AspNetCore.Components.WebView.Maui;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// Builds the app: the web view that hosts the Blazor components, and the renderer's services.
/// </summary>
internal static class MauiProgram
{
    /// <summary>
    /// Creates the app. Each platform's entry point calls it.
    /// </summary>
    /// <returns>The app.</returns>
    public static MauiApp CreateMauiApp()
    {
        MauiAppBuilder builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();
#if DEBUG
        // Lets the platform's web inspector (Edge, Chrome or Safari developer tools) attach to the web view.
        builder.Services.AddBlazorWebViewDeveloperTools();
#endif
        builder.Services.AddSampleRenderer(SampleRendererOptions.ForCurrentPlatform());
        return builder.Build();
    }
}
