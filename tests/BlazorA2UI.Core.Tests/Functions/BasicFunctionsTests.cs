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
    /// Proves that the invariant culture is formatted with as it is, so no named culture is asked for, which an app
    /// built with <c>InvariantGlobalization</c> does not have.
    /// </summary>
    [Fact]
    public void ResolveCulture_Invariant_KeepsInvariantCulture()
    {
        // Arrange
        CultureInfo invariant = CultureInfo.InvariantCulture;

        // Act
        CultureInfo resolved = BasicFunctions.ResolveCulture(invariant);

        // Assert
        resolved.ShouldBeSameAs(invariant);
    }

    /// <summary>
    /// Proves that with no culture given and the invariant culture current, the invariant culture is formatted with.
    /// </summary>
    [Fact]
    public void ResolveCulture_NoCultureWhileInvariantIsCurrent_KeepsInvariantCulture()
    {
        // Arrange
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo resolved;

        // Act
        try
        {
            resolved = BasicFunctions.ResolveCulture(null);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // Assert
        resolved.ShouldBeSameAs(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Proves that the basic catalog's number and currency formatting run with the invariant culture.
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
