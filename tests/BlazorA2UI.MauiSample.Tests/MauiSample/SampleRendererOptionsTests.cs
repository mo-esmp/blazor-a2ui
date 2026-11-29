namespace BlazorA2UI.Tests.MauiSample;

/// <summary>
/// Tests for the MAUI sample's settings.
/// </summary>
public sealed class SampleRendererOptionsTests
{
    /// <summary>
    /// Proves that outside Android the agent is reached on localhost, and that the app's own media folder is allowed
    /// only where the web view serves the app over https (Windows and Android).
    /// </summary>
    [Fact]
    public void ForCurrentPlatform_NotAndroid_UsesLocalhostAndHttpsAppMedia()
    {
        // Act
        SampleRendererOptions options = SampleRendererOptions.ForCurrentPlatform();

        // Assert
        options.AgentEndpoint.ShouldBe(new Uri("http://localhost:5080/a2ui"));
        options.MediaPrefixes.ShouldBe(OperatingSystem.IsWindows() ? [SampleRendererOptions.AppOrigin + "media/"] : []);
    }
}
