using System.Text.Json.Nodes;
using BlazorA2UI.Expressions;
using Shouldly;
using Xunit;

namespace BlazorA2UI.Tests.Expressions;

/// <summary>
/// Tests for <see cref="ExpressionParser"/> cases that the conformance suites do not cover.
/// </summary>
public sealed class ExpressionParserTests
{
    /// <summary>
    /// Proves that a call with an empty function name still parses, since only non-empty names must be UAX #31 identifiers.
    /// </summary>
    [Fact]
    public void Parse_EmptyFunctionName_ParsesAsCall()
    {
        // Arrange
        const string Input = "${()}";

        // Act
        List<JsonNode?> parts = ExpressionParser.Parse(Input);

        // Assert
        parts.Count.ShouldBe(1);
        JsonObject call = parts[0].ShouldBeOfType<JsonObject>();
        call["@call"]!.GetValue<string>().ShouldBe(string.Empty);
    }
}
