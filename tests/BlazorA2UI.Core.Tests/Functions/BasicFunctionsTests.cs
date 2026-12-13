using System.Globalization;
using System.Text.Json.Nodes;
using BlazorA2UI.Catalogs;
using BlazorA2UI.Evaluation;
using BlazorA2UI.Functions;
using BlazorA2UI.Processing;
using Shouldly;
using Xunit;

namespace BlazorA2UI.Tests.Functions;

/// <summary>
/// Tests for <see cref="BasicFunctions"/> behavior that the conformance suites do not cover.
/// </summary>
public sealed class BasicFunctionsTests
{
    /// <summary>
    /// Proves that the invariant culture is replaced by en-US where en-US exists, so formatting is as it was.
    /// </summary>
    [Fact]
    public void ResolveCulture_Invariant_IsEnUs()
    {
        // Arrange
        CultureInfo invariant = CultureInfo.InvariantCulture;

        // Act
        CultureInfo resolved = BasicFunctions.ResolveCulture(invariant);

        // Assert
        resolved.Name.ShouldBe("en-US");
    }

    /// <summary>
    /// Proves that where no named culture exists, as under <c>InvariantGlobalization</c>, the invariant culture is
    /// kept rather than the lookup's exception thrown.
    /// </summary>
    [Fact]
    public void ResolveCulture_InvariantWithoutNamedCultures_KeepsInvariantCulture()
    {
        // Arrange
        static CultureInfo NoNamedCultures(string name) => throw new CultureNotFoundException(nameof(name), name, "Only the invariant culture is supported.");

        // Act
        CultureInfo resolved = BasicFunctions.ResolveCulture(CultureInfo.InvariantCulture, NoNamedCultures);

        // Assert
        resolved.ShouldBeSameAs(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Proves that with no culture given and the invariant culture current, en-US is looked up, and the invariant
    /// culture kept when it cannot be.
    /// </summary>
    [Fact]
    public void ResolveCulture_NoCultureWhileInvariantIsCurrent_FallsBackOnlyWhenEnUsIsMissing()
    {
        // Arrange
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo found;
        CultureInfo missing;

        // Act
        try
        {
            found = BasicFunctions.ResolveCulture(null);
            missing = BasicFunctions.ResolveCulture(null, name => throw new CultureNotFoundException(nameof(name), name, "Only the invariant culture is supported."));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // Assert
        found.Name.ShouldBe("en-US");
        missing.ShouldBeSameAs(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Proves that a named culture is formatted with as it is.
    /// </summary>
    [Fact]
    public void ResolveCulture_NamedCulture_IsKept()
    {
        // Arrange
        CultureInfo german = CultureInfo.GetCultureInfo("de-DE");

        // Act
        CultureInfo resolved = BasicFunctions.ResolveCulture(german, name => throw new InvalidOperationException("No lookup expected."));

        // Assert
        resolved.ShouldBeSameAs(german);
    }

    /// <summary>
    /// Proves that the basic catalog created for the invariant culture formats numbers and currencies as 1.0.0 did.
    /// </summary>
    [Fact]
    public void Create_InvariantCulture_FormatsNumbersAndCurrencies()
    {
        // Arrange
        Catalog catalog = BasicCatalog.Create(CultureInfo.InvariantCulture);
        MessageProcessor processor = new([catalog]);
        processor.ProcessOrThrow(JsonNode.Parse($$$"""{"version":"1.0","createSurface":{"surfaceId":"s","catalogId":"{{{catalog.CatalogId}}}"}}"""));
        Surface surface = processor.Surfaces["s"];
        A2UIBinding number = new(surface, JsonNode.Parse("""{"@call":"formatNumber","args":{"value":1234.5}}"""), surface.RootContext);
        A2UIBinding currency = new(surface, JsonNode.Parse("""{"@call":"formatCurrency","args":{"value":1234.5,"currency":"XYZ"}}"""), surface.RootContext);

        // Act
        number.Refresh();
        currency.Refresh();

        // Assert
        number.Value.ShouldNotBeNull().GetValue<string>().ShouldBe("1,234.5");
        currency.Value.ShouldNotBeNull().GetValue<string>().ShouldBe("XYZ1,234.50");
    }
}
