namespace BlazorA2UI.MauiSample;

/// <summary>
/// The app: one window that shows the <see cref="MainPage"/>.
/// </summary>
internal sealed class App : Application
{
    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Title = "A2UI MAUI sample" };
}
