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
    /// A modal whose dialog holds controls, so it has a first and a last tab stop of its own.
    /// </summary>
    private const string FormTree = """
        [
          {"id":"root","component":"Modal","trigger":"open","content":"form"},
          {"id":"open","component":"Button","child":"openLabel","action":{"event":{"name":"opened"}}},
          {"id":"openLabel","component":"Text","text":"Open"},
          {"id":"form","component":"Column","children":["name","agree"]},
          {"id":"name","component":"TextField","label":"Name","value":{"@path":"/name"}},
          {"id":"agree","component":"CheckBox","label":"I agree","value":{"@path":"/agree"}}
        ]
        """;

    /// <summary>
    /// The data for <see cref="FormTree"/>.
    /// </summary>
    private const string FormData = """{"name":"","agree":false}""";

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
    /// Proves that Escape closes the modal and, when the focus helpers cannot run, focus returns to the trigger's
    /// wrapper.
    /// </summary>
    [Fact]
    public void KeyDown_EscapeWithoutHelpers_ClosesAndFocusesTriggerWrapper()
    {
        // Arrange
        using A2UITestHost host = new();
        host.Load(Tree);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();
        string[] dialogIds = [ReferenceId(surface, "[role=dialog]"), ReferenceId(surface, ".a2ui-modal-close")];

        // Act
        surface.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        surface.FindAll("[role=dialog]").ShouldBeEmpty();
        // As in KeyDown_Escape_FocusesTriggerControl, the trigger's wrapper is the captured element that is neither
        // the dialog nor its close button.
        string focusedId = LastFocusedId(host);
        focusedId.ShouldNotBeNullOrEmpty();
        focusedId.ShouldNotBeOneOf(dialogIds);
    }

    /// <summary>
    /// Proves that Escape returns focus to the control that opened the modal: the helpers focus the trigger's first tab
    /// stop, its button, and the wrapper is not focused.
    /// </summary>
    [Fact]
    public void KeyDown_Escape_FocusesTriggerControl()
    {
        // Arrange
        using A2UITestHost host = new();
        BunitJSModuleInterop module = SetUpHelpers(host);
        host.Load(FormTree, FormData);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger button").Click();
        string[] dialogIds = [ReferenceId(surface, "[role=dialog]"), ReferenceId(surface, ".a2ui-modal-close")];

        // Act
        surface.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        surface.FindAll("[role=dialog]").ShouldBeEmpty();
        // The trigger's wrapper is the modal's only other captured element; bUnit does not print its id, because it was
        // captured in the first render, so it is known as the one that is neither the dialog nor its close button.
        string focusedId = HelperTargetId(module, A2UIModal.FocusFirst);
        focusedId.ShouldNotBeNullOrEmpty();
        focusedId.ShouldNotBeOneOf(dialogIds);
        host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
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
    /// Proves that Tab past the dialog's last control reaches the trailing guard, which focuses the dialog's first
    /// control directly, so no Tab stop lands on the dialog itself.
    /// </summary>
    [Fact]
    public void Focus_TrailingGuard_FocusesFirstControl()
    {
        // Arrange
        using A2UITestHost host = new();
        BunitJSModuleInterop module = SetUpHelpers(host);
        host.Load(FormTree, FormData);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();

        // Act
        surface.FindAll(".a2ui-focus-guard")[1].Focus();

        // Assert
        HelperTargetId(module, A2UIModal.FocusFirst).ShouldBe(ReferenceId(surface, "[role=dialog]"));
        module.VerifyNotInvoke(A2UIModal.FocusLast);
        host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
    }

    /// <summary>
    /// Proves that Shift+Tab past the dialog's first control reaches the leading guard, which focuses the dialog's last
    /// control.
    /// </summary>
    [Fact]
    public void Focus_LeadingGuard_FocusesLastControl()
    {
        // Arrange
        using A2UITestHost host = new();
        BunitJSModuleInterop module = SetUpHelpers(host);
        host.Load(FormTree, FormData);
        IRenderedComponent<A2UISurface> surface = host.Render();
        surface.Find(".a2ui-modal-trigger").Click();

        // Act
        surface.FindAll(".a2ui-focus-guard")[0].Focus();

        // Assert
        HelperTargetId(module, A2UIModal.FocusLast).ShouldBe(ReferenceId(surface, "[role=dialog]"));
        module.VerifyNotInvoke(A2UIModal.FocusFirst);
        host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
    }

    /// <summary>
    /// Proves that when the focus helpers cannot run, the trailing guard still keeps focus inside by focusing the
    /// dialog, so the next Tab reaches the first control.
    /// </summary>
    [Fact]
    public void Focus_TrailingGuardWithoutHelpers_FocusesDialog()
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
    /// Proves that when the focus helpers cannot run, the leading guard still keeps focus inside by focusing the close
    /// button, the dialog's last element.
    /// </summary>
    [Fact]
    public void Focus_LeadingGuardWithoutHelpers_FocusesCloseButton()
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
    /// Sets up the focus helpers' module so that each helper reports that it moved focus.
    /// </summary>
    /// <param name="host">The host whose JavaScript calls are planned.</param>
    /// <returns>The module, whose calls the test verifies.</returns>
    private static BunitJSModuleInterop SetUpHelpers(A2UITestHost host)
    {
        BunitJSModuleInterop module = host.Context.JSInterop.SetupModule(A2UIModal.FocusModule);
        module.Setup<bool>(A2UIModal.FocusFirst, _ => true).SetResult(true);
        module.Setup<bool>(A2UIModal.FocusLast, _ => true).SetResult(true);
        return module;
    }

    /// <summary>
    /// Gets the id of the container that the one call to a focus helper searched.
    /// </summary>
    /// <param name="module">The focus helpers' module.</param>
    /// <param name="helper">The helper's name.</param>
    /// <returns>The container's element reference id.</returns>
    private static string HelperTargetId(BunitJSModuleInterop module, string helper) =>
        ((ElementReference)module.VerifyInvoke(helper).Arguments[0]!).Id; // Each helper always receives the container.

    /// <summary>
    /// Gets the id of the element that the last <c>FocusAsync</c> call focused.
    /// </summary>
    /// <param name="host">The host whose JavaScript calls are recorded.</param>
    /// <returns>The element reference's id.</returns>
    private static string LastFocusedId(A2UITestHost host) =>
        ((ElementReference)host.Context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2)[^1].Arguments[0]!).Id; // FocusAsync always passes the element; the first call focused the dialog on opening.

    /// <summary>
    /// Gets the element reference id that bUnit renders on an element captured with <c>@ref</c>.
    /// </summary>
    /// <param name="surface">The rendered surface.</param>
    /// <param name="selector">The element's CSS selector.</param>
    /// <returns>The element reference's id.</returns>
    private static string ReferenceId(IRenderedComponent<A2UISurface> surface, string selector) =>
        surface.Find(selector).GetAttribute("blazor:elementReference") ?? throw new InvalidOperationException($"{selector} has no element reference.");
}
