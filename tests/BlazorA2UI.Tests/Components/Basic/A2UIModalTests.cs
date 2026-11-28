using Microsoft.AspNetCore.Components;

namespace BlazorA2UI.Tests.Components.Basic;

/// <summary>
/// Tests for the <c>Modal</c> renderer's keyboard behavior.
/// </summary>
public sealed class A2UIModalTests
{
    /// <summary>
    /// The modal under test: a button opens a dialog holding one text.
    /// </summary>
    private const string Tree = """
        [
          {"id":"root","component":"Modal","trigger":"open","content":"body"},
          {"id":"open","component":"Button","child":"openLabel","action":{"event":{"name":"opened"}}},
          {"id":"openLabel","component":"Text","text":"Open"},
          {"id":"body","component":"Text","text":"Inside"}
        ]
        """;

    /// <summary>
    /// Proves that opening the modal moves focus into the dialog and surrounds it with focus guards that keep
    /// Tab inside.
    /// </summary>
    [Fact]
    public void Click_Trigger_FocusesDialogBetweenGuards()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();

        // Act
        surface.Find(".a2ui-modal-trigger").Click();

        // Assert
        surface.Find("[role=dialog]").GetAttribute("tabindex").ShouldBe("-1");
        surface.FindAll(".a2ui-focus-guard").Count.ShouldBe(2);
        host.Context.JSInterop.VerifyFocusAsyncInvoke();
    }

    /// <summary>
    /// Proves that Escape closes the modal and focus returns to the trigger.
    /// </summary>
    [Fact]
    public void KeyDown_Escape_ClosesAndRestoresFocus()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();

        // Act
        surface.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        surface.FindAll("[role=dialog]").ShouldBeEmpty();
        host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
    }

    /// <summary>
    /// Proves that the stylesheet gives the trigger a box, so that a browser lets focus return to it when the modal
    /// closes: an element with <c>display: contents</c> cannot take focus.
    /// </summary>
    [Fact]
    public void Stylesheet_TriggerRule_KeepsTriggerFocusable()
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "a2ui.css"));

        // Act
        int start = css.IndexOf(".a2ui-modal-trigger {", StringComparison.Ordinal);

        // Assert
        start.ShouldBeGreaterThanOrEqualTo(0);
        css[start..css.IndexOf('}', start)].ShouldNotContain("display: contents");
    }

    /// <summary>
    /// Proves that Tab past the close button, the dialog's last element, reaches the trailing guard, which sends
    /// focus to the dialog, so the next Tab starts again at the first field.
    /// </summary>
    [Fact]
    public void Focus_TrailingGuard_FocusesDialog()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();

        // Act
        surface.FindAll(".a2ui-focus-guard")[1].Focus();

        // Assert
        LastFocusedId(host).ShouldBe(ReferenceId(surface, "[role=dialog]"));
        surface.Find("[role=dialog]").ShouldNotBeNull();
    }

    /// <summary>
    /// Proves that Shift+Tab past the dialog's first field reaches the leading guard, which wraps focus to the close
    /// button, the dialog's last element, instead of leaving the dialog.
    /// </summary>
    [Fact]
    public void Focus_LeadingGuard_FocusesCloseButton()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();

        // Act
        surface.FindAll(".a2ui-focus-guard")[0].Focus();

        // Assert
        LastFocusedId(host).ShouldBe(ReferenceId(surface, ".a2ui-modal-close"));
        surface.Find("[role=dialog]").ShouldNotBeNull();
    }

    /// <summary>
    /// Proves that the close button comes after the content in the dialog, so that it is the last stop of Tab and the
    /// leading guard's wrap lands on the dialog's last element.
    /// </summary>
    [Fact]
    public void Click_Trigger_RendersCloseButtonAfterContent()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();

        // Act
        surface.Find(".a2ui-modal-trigger").Click();

        // Assert
        surface.Find("[role=dialog]").LastElementChild!.ClassName.ShouldBe("a2ui-modal-close"); // The dialog always renders the close button, so it has a last child.
    }

    /// <summary>
    /// Gets the id of the element that the last <c>FocusAsync</c> call focused.
    /// </summary>
    /// <param name="host">The host whose JavaScript calls are recorded.</param>
    /// <returns>The element reference's id.</returns>
    private static string LastFocusedId(A2UITestHost host) =>
        ((ElementReference)host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2)[^1].Arguments[0]!).Id; // FocusAsync always passes the element.

    /// <summary>
    /// Gets the element reference id that bUnit renders on an element captured with <c>@ref</c>.
    /// </summary>
    /// <param name="surface">The rendered surface.</param>
    /// <param name="selector">The element's CSS selector.</param>
    /// <returns>The element reference's id.</returns>
    private static string ReferenceId(IRenderedComponent<A2UISurface> surface, string selector) =>
        surface.Find(selector).GetAttribute("blazor:elementReference") ?? throw new InvalidOperationException($"{selector} has no element reference.");
}
