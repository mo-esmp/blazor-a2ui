using System.Diagnostics.CodeAnalysis;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// Decides which URLs the sample hands to the operating system. It has no MAUI dependency, so the sample's tests
/// link it and run on any platform.
/// </summary>
internal static class WebUrls
{
    /// <summary>
    /// Parses a URL that <c>openUrl</c> passed and accepts it only as an absolute http or https URI. The core also
    /// accepts same-host relative references, and on Unix-based platforms <see cref="Uri"/> reads a rooted path such as
    /// <c>/etc/hosts</c> as an absolute <c>file</c> URI, so the scheme is checked after parsing.
    /// </summary>
    /// <param name="url">The URL to open.</param>
    /// <param name="uri">The parsed URI when the result is true; otherwise null.</param>
    /// <returns>True for an absolute http or https URI; false for anything else, which must not be opened.</returns>
    public static bool TryParse(string url, [NotNullWhen(true)] out Uri? uri)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) && parsed.Scheme is "http" or "https")
        {
            uri = parsed;
            return true;
        }

        uri = null;
        return false;
    }
}
