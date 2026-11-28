namespace BlazorA2UI.MauiSample;

/// <summary>
/// The sample's settings. They are compiled in, so they come from the app and never from a message.
/// </summary>
internal sealed class SampleRendererOptions
{
    /// <summary>
    /// The address that <c>BlazorWebView</c> serves the app's own files from on Windows and Android. On iOS and Mac
    /// Catalyst it serves them from <c>app://0.0.0.1/</c>, which the media allowlist does not accept, as it accepts only
    /// http and https.
    /// </summary>
    public const string AppOrigin = "https://0.0.0.1/";

    /// <summary>
    /// Gets the agent's endpoint.
    /// </summary>
    public required Uri AgentEndpoint { get; init; }

    /// <summary>
    /// Gets the URL prefixes images may load from. Any other image renders as a blocked placeholder.
    /// </summary>
    public required string[] MediaPrefixes { get; init; }

    /// <summary>
    /// Gets the settings for the platform the app runs on. The Android emulator reaches the computer's
    /// <c>localhost</c> at <c>10.0.2.2</c>; the other platforms reach it as <c>localhost</c>. The app's own media folder
    /// is on the allowlist where its address is https.
    /// </summary>
    /// <returns>The settings.</returns>
    public static SampleRendererOptions ForCurrentPlatform() => new()
    {
        AgentEndpoint = new(OperatingSystem.IsAndroid() ? "http://10.0.2.2:5080/a2ui" : "http://localhost:5080/a2ui"),
        MediaPrefixes = OperatingSystem.IsWindows() || OperatingSystem.IsAndroid() ? [AppOrigin + "media/"] : [],
    };
}
