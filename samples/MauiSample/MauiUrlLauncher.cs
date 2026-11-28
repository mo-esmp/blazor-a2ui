using BlazorA2UI.Functions;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// Opens the URLs of the basic catalog's <c>openUrl</c> function in the system browser. The core has already checked
/// that the URL is http or https and that a user action asked for it.
/// </summary>
internal sealed class MauiUrlLauncher : IA2UIUrlLauncher
{
    /// <summary>
    /// Opens an absolute URL in the system browser. A relative URL is ignored: it would point into the app's own web
    /// view, where the sample has nothing to open.
    /// </summary>
    /// <param name="url">The URL to open.</param>
    /// <param name="cancellationToken">Not used: the system opens the browser at once.</param>
    /// <returns>A task that completes when the system has been asked to open the URL.</returns>
    public async ValueTask OpenAsync(string url, CancellationToken cancellationToken = default)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            await Launcher.Default.OpenAsync(uri);
        }
    }
}
