using UIKit;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// The process entry point.
/// </summary>
public static class Program
{
    /// <summary>
    /// Starts UIKit with the <see cref="AppDelegate"/>.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}
