namespace BlazorA2UI.Tests.MauiSample;

/// <summary>
/// Tests for the check that decides which URLs the MAUI sample hands to the operating system's launcher.
/// </summary>
public sealed class WebUrlsTests
{
    /// <summary>
    /// Proves that absolute http and https URLs are accepted as they are.
    /// </summary>
    /// <param name="url">The URL.</param>
    [Theory]
    [InlineData("https://a2ui.org/")]
    [InlineData("http://localhost:5080/menu?day=1")]
    public void TryParse_WebUrl_Accepts(string url)
    {
        // Act
        bool accepted = WebUrls.TryParse(url, out Uri? uri);

        // Assert
        accepted.ShouldBeTrue();
        uri.ShouldNotBeNull().AbsoluteUri.ShouldBe(url);
    }

    /// <summary>
    /// Proves that anything but an absolute http or https URL is refused, including a root-relative reference, which
    /// <see cref="Uri"/> reads as a local <c>file</c> URI on Unix-based platforms.
    /// </summary>
    /// <param name="url">The URL.</param>
    [Theory]
    [InlineData("/etc/hosts")]
    [InlineData("/menu")]
    [InlineData("menu/today")]
    [InlineData("file:///etc/hosts")]
    [InlineData(@"\\server\share\file.txt")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("")]
    public void TryParse_NotWebUrl_Refuses(string url)
    {
        // Act
        bool accepted = WebUrls.TryParse(url, out Uri? uri);

        // Assert
        accepted.ShouldBeFalse();
        uri.ShouldBeNull();
    }
}
