namespace BlazorA2UI.MauiSample.WinUI;

/// <summary>
/// The Windows entry point. WinUI needs its own application class, named in <c>App.xaml</c>; it is in a
/// <c>WinUI</c> namespace, as in the MAUI template, so it does not clash with the app's <see cref="MauiSample.App"/>.
/// </summary>
public partial class App : MauiWinUIApplication
{
    /// <summary>
    /// Creates the WinUI application.
    /// </summary>
    public App() => InitializeComponent();

    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
