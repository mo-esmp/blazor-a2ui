using BlazorA2UI.Functions;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// Opens the URLs of the basic catalog's <c>openUrl</c> function in the system browser. The core has already checked
/// that the URL is http or https and that a user action asked for it.
/// </summary>
internal sealed class MauiUrlLauncher : IA2UIUrlLauncher
{
    /// <summary>
    /// Opens an absolute http or https URL in the system browser. Anything else is ignored: a relative reference would
    /// point into the app's own web view, where the sample has nothing to open, and on Unix-based platforms a rooted
    /// path parses as a <c>file</c> URI, which must never reach the operating system's launcher.
    /// </summary>
    /// <param name="url">The URL to open.</param>
    /// <param name="cancellationToken">Not used: the system opens the browser at once.</param>
    /// <returns>A task that completes when the system has been asked to open the URL.</returns>
    public async ValueTask OpenAsync(string url, CancellationToken cancellationToken = default)
    {
        if (WebUrls.TryParse(url, out Uri? uri))
        {
            await Launcher.Default.OpenAsync(uri);
        }
    }
}
