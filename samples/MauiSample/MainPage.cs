using BlazorA2UI.MauiSample.Components;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// The app's only native page: a <see cref="BlazorWebView"/> that fills it and renders the Blazor <see cref="Routes"/>.
/// </summary>
internal sealed class MainPage : ContentPage
{
    /// <summary>
    /// Creates the page and its web view.
    /// </summary>
    public MainPage()
    {
        BlazorWebView webView = new() { HostPage = "wwwroot/index.html" };
        webView.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(Routes) });
        Content = webView;
    }
}
