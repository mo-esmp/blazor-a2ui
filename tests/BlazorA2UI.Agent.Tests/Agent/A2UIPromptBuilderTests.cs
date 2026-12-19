using System.Text.RegularExpressions;
using BlazorA2UI.Catalogs;
using BlazorA2UI.Processing;

namespace BlazorA2UI.Tests.Agent;

/// <summary>
/// Tests for <see cref="A2UIPromptBuilder"/>.
/// </summary>
public sealed partial class A2UIPromptBuilderTests
{
    /// <summary>
    /// The messages of a static UI: creating a surface and updating its components.
    /// </summary>
    private static readonly A2UIAgentMessages s_staticMessages = A2UIAgentMessages.CreateSurface | A2UIAgentMessages.UpdateComponents;

    /// <summary>
    /// The common types a static catalog's prompt leaves out with <see cref="A2UIPromptBuilder.StaticOnly"/>.
    /// </summary>
    private static readonly string[] s_staticRemovedTypes =
    [
        "AccessibilityAttributes", "Extensions", "DataBinding", "DynamicString", "DynamicNumber", "DynamicBoolean",
        "FunctionCall", "FunctionCommon", "IndexSystemFunction",
    ];

    /// <summary>
    /// Proves that the prompt has the rules, the schema section with every part, and the end of the section.
    /// </summary>
    [Fact]
    public void Build_BasicCatalog_WritesRulesAndSchemaSection()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);

        // Act
        string prompt = builder.Build();

        // Assert
        prompt.ShouldStartWith(builder.Rules);
        prompt.ShouldContain(A2UIResponseParser.OpenTag);
        prompt.ShouldContain(A2UIResponseParser.CloseTag);
        prompt.ShouldContain(A2UIPromptBuilder.SchemaBlockStart);
        prompt.ShouldContain(A2UIPromptBuilder.SchemaBlockEnd);
        Section(prompt, "Agent to Renderer Schema").ShouldNotBeNull();
        Section(prompt, "Common Types Schema").ShouldNotBeNull();
        JsonObject catalog = Section(prompt, "Catalog Schema").ShouldNotBeNull();
        catalog["catalogId"]!.GetValue<string>().ShouldBe(BasicCatalog.CatalogId);
        catalog["protocolVersion"]!.GetValue<string>().ShouldBe(A2UIProtocol.Version);
        catalog["components"]!.AsObject().ContainsKey("Button").ShouldBeTrue();
    }

    /// <summary>
    /// Proves that by default the protocol schema keeps only the four UI messages and the definitions they use.
    /// </summary>
    [Fact]
    public void Build_DefaultMessages_SchemaKeepsOnlyUiMessages()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);

        // Act
        JsonObject schema = Section(builder.Build(), "Agent to Renderer Schema").ShouldNotBeNull();

        // Assert
        schema["oneOf"]!.AsArray().Count.ShouldBe(4);
        JsonObject defs = schema["$defs"]!.AsObject();
        defs.ContainsKey("CreateSurfaceMessage").ShouldBeTrue();
        defs.ContainsKey("DeleteSurfaceMessage").ShouldBeTrue();
        defs.ContainsKey("CallRendererFunctionMessage").ShouldBeFalse();
        defs.ContainsKey("AgentFunctionResponseMessage").ShouldBeFalse();
        builder.Rules.ShouldContain("createSurface, updateComponents, updateDataModel, deleteSurface.");
        builder.Rules.ShouldNotContain("callRendererFunction");
    }

    /// <summary>
    /// Proves that allowing one message keeps only that message in the schema and the rules.
    /// </summary>
    [Fact]
    public void Build_OneMessage_SchemaKeepsOnlyThatMessage()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.CallRendererFunction };

        // Act
        JsonObject schema = Section(builder.Build(), "Agent to Renderer Schema").ShouldNotBeNull();

        // Assert
        schema["oneOf"]!.AsArray().Count.ShouldBe(1);
        schema["$defs"]!.AsObject().Select(p => p.Key).ShouldBe(["CallRendererFunctionMessage"]);
        builder.Rules.ShouldContain("Use only these messages: callRendererFunction.");
    }

    /// <summary>
    /// Proves that the rules state the component id rule the parser enforces when the model may write components.
    /// </summary>
    [Fact]
    public void Rules_UpdateComponentsAllowed_StateComponentIdRule()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);

        // Act
        string rules = builder.Rules;

        // Assert
        rules.ShouldContain("Each component id MUST be a Unicode identifier (UAX #31)");
        rules.ShouldContain("\"card_1\", not \"card-1\"");
    }

    /// <summary>
    /// Proves that the rules state the component id rule when the model may only create surfaces, since createSurface can carry components.
    /// </summary>
    [Fact]
    public void Rules_OnlyCreateSurfaceAllowed_StateComponentIdRule()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.CreateSurface };

        // Act
        string rules = builder.Rules;

        // Assert
        rules.ShouldContain("Each component id MUST be a Unicode identifier (UAX #31)");
    }

    /// <summary>
    /// Proves that the rules leave the component id rule out when the model may write neither createSurface nor updateComponents.
    /// </summary>
    [Fact]
    public void Rules_NoComponentMessagesAllowed_OmitComponentIdRule()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.CallRendererFunction };

        // Act
        string rules = builder.Rules;

        // Assert
        rules.ShouldNotContain("component id");
    }

    /// <summary>
    /// Proves that every message is in the schema when all are allowed.
    /// </summary>
    [Fact]
    public void Build_AllMessages_SchemaHasEveryMessage()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.All };

        // Act
        JsonObject schema = Section(builder.Build(), "Agent to Renderer Schema").ShouldNotBeNull();

        // Assert
        schema["oneOf"]!.AsArray().Count.ShouldBe(6);
    }

    /// <summary>
    /// Proves that a prompt with no allowed message is refused.
    /// </summary>
    [Fact]
    public void Build_NoAllowedMessages_Throws()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.None };

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    /// <summary>
    /// Proves that every common type the prompt refers to is defined in its common types section, and that the
    /// section holds nothing else.
    /// </summary>
    [Fact]
    public void Build_BasicCatalog_CommonTypesHoldExactlyWhatIsUsed()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);

        // Act
        string prompt = builder.Build();

        // Assert
        JsonObject commonTypes = Section(prompt, "Common Types Schema").ShouldNotBeNull();
        HashSet<string> defined = [.. commonTypes["$defs"]!.AsObject().Select(p => p.Key)];
        HashSet<string> referenced = [.. CommonRef().Matches(prompt).Select(m => m.Groups[1].Value)];
        referenced.ShouldBeSubsetOf(defined);
        defined.ShouldNotBeEmpty();
        foreach (string name in defined)
        {
            bool used = referenced.Contains(name) || prompt.Contains($"\"#/$defs/{name}\"", StringComparison.Ordinal);
            used.ShouldBeTrue($"'{name}' is in the common types but nothing refers to it.");
        }
    }

    /// <summary>
    /// Proves that functions only the agent may call are left out, and functions declared in code are described.
    /// </summary>
    [Fact]
    public void Build_CodeFunctions_DropsAgentOnlyAndDescribesTheRest()
    {
        // Arrange
        JsonObject args = new() { ["type"] = "object", ["properties"] = new JsonObject { ["key"] = new JsonObject { ["type"] = "string" } } };
        Catalog catalog = BasicCatalog.Create().Extend(functions:
        [
            new FunctionDefinition("lookup") { AllowedCallers = AllowedCallers.RendererOrAgent, ArgsSchema = args, Description = "Looks a key up.", ReturnType = "string" },
            new FunctionDefinition("notify") { AllowedCallers = AllowedCallers.AgentOnly },
        ]);
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        JsonObject document = Section(builder.Build(), "Catalog Schema").ShouldNotBeNull();

        // Assert
        JsonObject functions = document["functions"]!.AsObject();
        functions.ContainsKey("notify").ShouldBeFalse();
        functions.ContainsKey("formatString").ShouldBeTrue();
        JsonObject lookup = functions["lookup"]!.AsObject();
        lookup["description"]!.GetValue<string>().ShouldBe("Looks a key up.");
        lookup["allowedCallers"]!.GetValue<string>().ShouldBe("rendererOrAgent");
        lookup["returnType"]!.GetValue<string>().ShouldBe("string");
        lookup["properties"]!["@call"]!["const"]!.GetValue<string>().ShouldBe("lookup");
        JsonNode.DeepEquals(lookup["properties"]!["args"], args).ShouldBeTrue();
    }

    /// <summary>
    /// Proves that the catalog's own document is not changed by building the prompt.
    /// </summary>
    [Fact]
    public void Build_AgentOnlyFunction_LeavesCatalogDocumentUnchanged()
    {
        // Arrange
        JsonObject source = BasicCatalog.GetDocument();
        source["functions"]!["notify"] = new JsonObject { ["type"] = "object", ["allowedCallers"] = "agentOnly" };
        Catalog catalog = Catalog.FromJson(source);
        JsonObject document = catalog.Document!; // Set: the catalog was read from a document.
        string before = document.ToJsonString();
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        string prompt = builder.Build();

        // Assert
        Section(prompt, "Catalog Schema")!["functions"]!.AsObject().ContainsKey("notify").ShouldBeFalse();
        document.ToJsonString().ShouldBe(before);
    }

    /// <summary>
    /// Proves that a function the document marks <c>agentOnly</c> is left out even when the catalog has no definition
    /// for it.
    /// </summary>
    [Fact]
    public void Build_AgentOnlyFunctionOnlyInDocument_IsLeftOut()
    {
        // Arrange
        JsonObject document = new()
        {
            ["functions"] = new JsonObject
            {
                ["notify"] = new JsonObject { ["type"] = "object", ["allowedCallers"] = "agentOnly" },
                ["lookup"] = new JsonObject { ["type"] = "object", ["allowedCallers"] = "rendererOrAgent" },
            },
        };
        Catalog catalog = new("urn:tools", [], [], document: document);
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        JsonObject schema = Section(builder.Build(), "Catalog Schema").ShouldNotBeNull();

        // Assert
        schema["functions"]!.AsObject().Select(p => p.Key).ShouldBe(["lookup"]);
    }

    /// <summary>
    /// Proves that a function replaced with <see cref="Catalog.Extend"/> is described as replaced, keeping the
    /// document's other annotations.
    /// </summary>
    [Fact]
    public void Build_OverriddenFunction_UsesNewDefinition()
    {
        // Arrange
        Catalog catalog = BasicCatalog.Create().Extend(functions:
        [
            new FunctionDefinition("required") { Description = "Overridden.", ReturnType = "string", AllowedCallers = AllowedCallers.RendererOrAgent, RequiresUserActivation = true },
        ]);
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        JsonObject document = Section(builder.Build(), "Catalog Schema").ShouldNotBeNull();

        // Assert
        JsonObject required = document["functions"]!["required"]!.AsObject();
        required["description"]!.GetValue<string>().ShouldBe("Overridden.");
        required["returnType"]!.GetValue<string>().ShouldBe("string");
        required["allowedCallers"]!.GetValue<string>().ShouldBe("rendererOrAgent");
        required["requiresUserActivation"]!.GetValue<bool>().ShouldBeTrue();
        required["properties"]!.AsObject().ContainsKey("args").ShouldBeFalse();
        required["type"]!.GetValue<string>().ShouldBe("object");
    }

    /// <summary>
    /// Proves that functions read from the catalog's document are written exactly as the document has them.
    /// </summary>
    [Fact]
    public void Build_DocumentFunctions_AreUnchanged()
    {
        // Arrange
        JsonObject source = BasicCatalog.GetDocument();
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);

        // Act
        JsonObject document = Section(builder.Build(), "Catalog Schema").ShouldNotBeNull();

        // Assert
        JsonNode.DeepEquals(document["functions"], source["functions"]).ShouldBeTrue();
    }

    /// <summary>
    /// Proves that a component the catalog's document does not describe is refused, since the model could not learn it.
    /// </summary>
    [Fact]
    public void Build_UndescribedComponent_Throws()
    {
        // Arrange
        Catalog catalog = BasicCatalog.Create().Extend(components: [new ComponentDefinition("Chart")]);
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("Chart");
    }

    /// <summary>
    /// Proves that each catalog's instructions follow the schema section, and a catalog without any is skipped.
    /// </summary>
    [Fact]
    public void Build_CatalogInstructions_FollowSchemaSection()
    {
        // Arrange
        Catalog tools = new("urn:tools", [], [], instructions: "  Use lookup for prices.  \n");
        Catalog plain = new("urn:plain", [], []);
        A2UIPromptBuilder builder = new([plain, tools]);

        // Act
        string prompt = builder.Build();

        // Assert
        int end = prompt.IndexOf(A2UIPromptBuilder.SchemaBlockEnd, StringComparison.Ordinal);
        prompt.IndexOf("### Instructions for catalog urn:tools:\nUse lookup for prices.\n", StringComparison.Ordinal).ShouldBeGreaterThan(end);
        prompt.ShouldNotContain("### Instructions for catalog urn:plain");
    }

    /// <summary>
    /// Proves that a catalog's instructions are written once, after the schema section, and not again inside its
    /// schema, while the catalog's own document keeps them.
    /// </summary>
    [Fact]
    public void Build_CatalogDocumentWithInstructions_WritesThemOnce()
    {
        // Arrange
        Catalog catalog = Catalog.FromJson(BasicCatalog.GetDocument());
        string instructions = catalog.Instructions!.Trim(); // Set: the basic catalog's document has instructions.
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        string prompt = builder.Build();

        // Assert
        Section(prompt, "Catalog Schema")!.ContainsKey("instructions").ShouldBeFalse();
        int first = prompt.IndexOf(instructions, StringComparison.Ordinal);
        first.ShouldBeGreaterThan(prompt.IndexOf(A2UIPromptBuilder.SchemaBlockEnd, StringComparison.Ordinal));
        prompt.IndexOf(instructions, first + 1, StringComparison.Ordinal).ShouldBe(-1);
        catalog.Document!.ContainsKey("instructions").ShouldBeTrue();
    }

    /// <summary>
    /// Proves that a catalog with no instructions of its own keeps its document's instructions in the schema.
    /// </summary>
    /// <param name="instructions">The catalog's own instructions: none or blank.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Build_DocumentInstructionsWithoutCatalogInstructions_KeepsThemInSchema(string? instructions)
    {
        // Arrange
        JsonObject document = new() { ["instructions"] = "Prefer cards for summaries." };
        Catalog catalog = new("urn:a", [], [], instructions: instructions, document: document);
        A2UIPromptBuilder builder = new([catalog]);

        // Act
        string prompt = builder.Build();

        // Assert
        Section(prompt, "Catalog Schema")!["instructions"]!.GetValue<string>().ShouldBe("Prefer cards for summaries.");
        prompt.IndexOf("Prefer cards for summaries.", StringComparison.Ordinal).ShouldBeLessThan(prompt.IndexOf(A2UIPromptBuilder.SchemaBlockEnd, StringComparison.Ordinal));
        prompt.ShouldNotContain("### Instructions for catalog");
    }

    /// <summary>
    /// Proves that an example is written as a block that the parser reads back into the same messages.
    /// </summary>
    [Fact]
    public void Build_Example_WritesBlockTheParserReads()
    {
        // Arrange
        JsonObject create = A2UIMessages.CreateSurface("main", new Text { Content = "Hello" });
        JsonObject update = A2UIMessages.UpdateDataModel("main", "/name", "Ada");
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);
        builder.Examples.Add([create, update]);

        // Act
        string prompt = builder.Build();

        // Assert
        string examples = prompt[prompt.IndexOf("### Examples:", StringComparison.Ordinal)..];
        A2UIMessagePart[] messages = [.. A2UIResponseParser.Parse(examples).OfType<A2UIMessagePart>()];
        messages.Length.ShouldBe(2);
        JsonNode.DeepEquals(messages[0].Message, create).ShouldBeTrue();
        JsonNode.DeepEquals(messages[1].Message, update).ShouldBeTrue();
    }

    /// <summary>
    /// Proves that an example a renderer would reject is refused when the prompt is built.
    /// </summary>
    [Fact]
    public void Build_InvalidExample_Throws()
    {
        // Arrange
        JsonObject delete = JsonNode.Parse("""{"version":"1.0","deleteSurface":{"surfaceId":5}}""")!.AsObject();
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]);
        builder.Examples.Add([delete]);

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldStartWith("Example 1 would be rejected by the renderer");
    }

    /// <summary>
    /// Proves that an example with a message the prompt does not allow is refused.
    /// </summary>
    [Fact]
    public void Build_ExampleWithDisallowedMessage_Throws()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = A2UIAgentMessages.CreateSurface };
        builder.Examples.Add([A2UIMessages.DeleteSurface("main")]);

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("'deleteSurface'");
    }

    /// <summary>
    /// Proves that for a static catalog the setting leaves out the data model, the accessibility attributes, the
    /// metadata and every common type only they use, while the example still validates and reads back unchanged.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyStaticCatalog_LeavesOutUnusedSchema()
    {
        // Arrange
        JsonObject example = StaticExample();
        A2UIPromptBuilder full = new([StaticCatalog()]) { AllowedMessages = s_staticMessages };
        A2UIPromptBuilder trimmed = new([StaticCatalog()]) { AllowedMessages = s_staticMessages, StaticOnly = true };
        full.Examples.Add([example]);
        trimmed.Examples.Add([example]);

        // Act
        string fullPrompt = full.Build();
        string trimmedPrompt = trimmed.Build();

        // Assert
        JsonObject fullTypes = Section(fullPrompt, "Common Types Schema").ShouldNotBeNull();
        JsonObject trimmedTypes = Section(trimmedPrompt, "Common Types Schema").ShouldNotBeNull();
        foreach (string name in s_staticRemovedTypes)
        {
            fullTypes["$defs"]!.AsObject().ContainsKey(name).ShouldBeTrue($"'{name}' is missing without the setting.");
        }

        trimmedTypes["$defs"]!.AsObject().Select(p => p.Key).ShouldBe(["ComponentId", "ComponentCommon", "ChildList"], ignoreOrder: true);
        trimmedTypes["$defs"]!["ComponentCommon"]!["properties"]!.AsObject().Select(p => p.Key).ShouldBe(["id", "@catalogId"]);
        JsonObject protocol = Section(trimmedPrompt, "Agent to Renderer Schema").ShouldNotBeNull();
        protocol["$defs"]!["CreateSurfaceMessage"]!["properties"]!["createSurface"]!["properties"]!.AsObject().Select(p => p.Key)
            .ShouldBe(["surfaceId", "catalogId", "components"]);
        trimmedPrompt.ShouldNotContain("common_types.json#/$defs/Extensions");
        trimmedPrompt.Length.ShouldBeLessThan(fullPrompt.Length);
        string examples = trimmedPrompt[trimmedPrompt.IndexOf("### Examples:", StringComparison.Ordinal)..];
        A2UIMessagePart message = A2UIResponseParser.Parse(examples).OfType<A2UIMessagePart>().ShouldHaveSingleItem();
        JsonNode.DeepEquals(message.Message, example).ShouldBeTrue();
    }

    /// <summary>
    /// Proves that the setting keeps the dynamic values a catalog's own components reference, drops the accessibility
    /// attributes and extensions, and leaves every common type in the prompt defined and used.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyBasicCatalog_KeepsWhatComponentsReference()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = s_staticMessages, StaticOnly = true };

        // Act
        string prompt = builder.Build();

        // Assert
        JsonObject commonTypes = Section(prompt, "Common Types Schema").ShouldNotBeNull();
        JsonObject defs = commonTypes["$defs"]!.AsObject();
        defs.ContainsKey("AccessibilityAttributes").ShouldBeFalse();
        defs.ContainsKey("Extensions").ShouldBeFalse();
        defs.ContainsKey("DynamicString").ShouldBeTrue();
        defs.ContainsKey("DataBinding").ShouldBeTrue();
        HashSet<string> referenced = [.. CommonRef().Matches(prompt).Select(m => m.Groups[1].Value)];
        referenced.ShouldBeSubsetOf([.. defs.Select(p => p.Key)]);
        foreach ((string name, JsonNode? _) in defs)
        {
            bool used = referenced.Contains(name) || prompt.Contains($"\"#/$defs/{name}\"", StringComparison.Ordinal);
            used.ShouldBeTrue($"'{name}' is in the common types but nothing refers to it.");
        }
    }

    /// <summary>
    /// Proves that the setting changes nothing when it is off: the prompt is the same as a builder's that never set it.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyOff_MatchesDefault()
    {
        // Arrange
        A2UIPromptBuilder unset = new([BasicCatalog.Create(), StaticCatalog()]);
        A2UIPromptBuilder off = new([BasicCatalog.Create(), StaticCatalog()]) { StaticOnly = false };

        // Act
        string expected = unset.Build();
        string actual = off.Build();

        // Assert
        actual.ShouldBe(expected);
        actual.ShouldContain("\"#/$defs/AccessibilityAttributes\"");
        actual.ShouldContain("\"dataModel\":");
    }

    /// <summary>
    /// Proves that an example using a property the setting leaves out is refused, naming the property.
    /// </summary>
    /// <param name="json">The example message.</param>
    /// <param name="property">The property the error names.</param>
    [Theory]
    [InlineData("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","dataModel":{"a":1}}}""", "createSurface.dataModel")]
    [InlineData("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","sendDataModel":true}}""", "createSurface.sendDataModel")]
    [InlineData("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","metadata":{}}}""", "createSurface.metadata")]
    [InlineData("""{"version":"1.0","updateComponents":{"surfaceId":"main","components":[{"id":"root","component":"Text","text":"Hi","@accessibility":{"label":"Hi"}}]}}""", "@accessibility")]
    [InlineData("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","components":[{"id":"root","component":"Text","text":"Hi","@metadata":{}}]}}""", "@metadata")]
    public void Build_StaticOnlyExampleUsesRemovedProperty_Throws(string json, string property)
    {
        // Arrange
        A2UIPromptBuilder builder = new([StaticCatalog()]) { AllowedMessages = s_staticMessages, StaticOnly = true };
        builder.Examples.Add([JsonNode.Parse(json)!.AsObject()]);

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe($"Example 1 uses '{property}', which StaticOnly leaves out of the prompt.");
    }

    /// <summary>
    /// Proves that the same example is accepted when the setting is off, so the refusal comes from the setting alone.
    /// </summary>
    [Fact]
    public void Build_ExampleWithDataModelWithoutStaticOnly_IsWritten()
    {
        // Arrange
        JsonObject example = JsonNode.Parse("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","dataModel":{"a":1}}}""")!.AsObject();
        A2UIPromptBuilder builder = new([StaticCatalog()]) { AllowedMessages = s_staticMessages };
        builder.Examples.Add([example]);

        // Act
        string prompt = builder.Build();

        // Assert
        prompt.ShouldContain("\"dataModel\":{\"a\":1}");
    }

    /// <summary>
    /// Proves that a catalog component that requires a property the setting leaves out is refused, naming both.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyCatalogRequiresAccessibility_Throws()
    {
        // Arrange
        Catalog catalog = Catalog.FromJson("""
            {"catalogId":"urn:labelled","protocolVersion":"1.0","components":{
             "Badge":{"type":"object","allOf":[{"required":["@accessibility"]}],"properties":{"component":{"const":"Badge"}},"required":["component"]}}}
            """);
        A2UIPromptBuilder builder = new([catalog]) { StaticOnly = true };

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message
            .ShouldBe("Catalog 'urn:labelled' has a component 'Badge' that requires '@accessibility', which StaticOnly leaves out of the prompt.");
    }

    /// <summary>
    /// Proves that the setting writes the basic catalog's static instructions, whose examples have no data model, while
    /// the default prompt keeps the published ones.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyBasicCatalog_WritesStaticInstructions()
    {
        // Arrange
        A2UIPromptBuilder full = new([BasicCatalog.Create()]) { AllowedMessages = s_staticMessages };
        A2UIPromptBuilder trimmed = new([BasicCatalog.Create()]) { AllowedMessages = s_staticMessages, StaticOnly = true };

        // Act
        string fullPrompt = full.Build();
        string trimmedPrompt = trimmed.Build();

        // Assert
        fullPrompt.ShouldContain(BasicCatalog.Create().Instructions!.Trim());
        fullPrompt.ShouldContain("\"dataModel\": {");
        trimmedPrompt.ShouldContain($"### Instructions for catalog {BasicCatalog.CatalogId}:\n{StaticInstructions.Basic.Trim()}\n");
        trimmedPrompt.ShouldNotContain("dataModel");
        trimmedPrompt.ShouldNotContain("\"@path\": \"/form");
    }

    /// <summary>
    /// Proves that every example in the basic catalog's static instructions passes the static checks and the validator.
    /// </summary>
    [Fact]
    public void Build_StaticInstructionExamples_AreValidStaticExamples()
    {
        // Arrange
        A2UIPromptBuilder builder = new([BasicCatalog.Create()]) { AllowedMessages = s_staticMessages, StaticOnly = true };
        MatchCollection blocks = JsonFence().Matches(StaticInstructions.Basic);
        foreach (Match block in blocks)
        {
            builder.Examples.Add([.. JsonNode.Parse(block.Groups[1].Value)!.AsArray().Select(m => m!.AsObject())]);
        }

        // Act
        string prompt = builder.Build();

        // Assert
        blocks.Count.ShouldBe(2);
        A2UIResponseParser.Parse(prompt[prompt.IndexOf("### Examples:", StringComparison.Ordinal)..]).OfType<A2UIMessagePart>().Count().ShouldBe(2);
    }

    /// <summary>
    /// Proves that the setting replaces the description of createSurface, which offers the data model, and mentions a
    /// later updateComponents only when that message is allowed.
    /// </summary>
    /// <param name="updateComponents">Whether updateComponents is allowed.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Build_StaticOnly_DescribesCreateSurfaceWithoutDataModel(bool updateComponents)
    {
        // Arrange
        A2UIAgentMessages allowed = updateComponents ? s_staticMessages : A2UIAgentMessages.CreateSurface;
        A2UIPromptBuilder builder = new([StaticCatalog()]) { AllowedMessages = allowed, StaticOnly = true };

        // Act
        JsonObject protocol = Section(builder.Build(), "Agent to Renderer Schema").ShouldNotBeNull();

        // Assert
        string description = protocol["$defs"]!["CreateSurfaceMessage"]!["properties"]!["createSurface"]!["description"]!.GetValue<string>();
        description.ShouldBe(StaticInstructions.CreateSurface(updateComponents));
        description.ShouldNotContain("dataModel");
        description.ShouldNotContain("updateDataModel");
        description.ShouldContain("surfaceId MUST be globally unique");
        description.Contains("'updateComponents'", StringComparison.Ordinal).ShouldBe(updateComponents);
    }

    /// <summary>
    /// Proves that a requirement in a definition the component reaches through a local reference is found, as an inline
    /// one is.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyRequirementThroughLocalReference_Throws()
    {
        // Arrange
        Catalog catalog = Catalog.FromJson("""
            {"catalogId":"urn:labelled","protocolVersion":"1.0","$defs":{"Labelled":{"required":["@accessibility"]},"Loop":{"allOf":[{"$ref":"#/$defs/Loop"}]}},"components":{
             "Badge":{"type":"object","allOf":[{"$ref":"#/$defs/Loop"},{"$ref":"#/$defs/Labelled"}],"properties":{"component":{"const":"Badge"}},"required":["component"]}}}
            """);
        A2UIPromptBuilder builder = new([catalog]) { StaticOnly = true };

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message
            .ShouldBe("Catalog 'urn:labelled' has a component 'Badge' that requires '@accessibility', which StaticOnly leaves out of the prompt.");
    }

    /// <summary>
    /// Proves that a component that Extend replaced with a definition requiring an omitted property is refused, although
    /// the catalog's document still describes the old one.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyExtendedComponentRequiresMetadata_Throws()
    {
        // Arrange
        ComponentDefinition text = new("Text") { Properties = new HashSet<string> { "text" }, Required = new HashSet<string> { "text", "@metadata" } };
        Catalog catalog = StaticCatalog().Extend(components: [text]);
        A2UIPromptBuilder builder = new([catalog]) { StaticOnly = true };

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message
            .ShouldBe("Catalog 'urn:static' has a component 'Text' that requires '@metadata', which StaticOnly leaves out of the prompt.");
    }

    /// <summary>
    /// Proves that an alternative requiring an omitted property is accepted when another alternative does without it,
    /// and refused when every alternative needs one.
    /// </summary>
    /// <param name="keyword">The combinator, anyOf or oneOf.</param>
    /// <param name="alternatives">The alternatives' JSON.</param>
    /// <param name="refused">Whether the prompt is refused.</param>
    [Theory]
    [InlineData("anyOf", """[{"required":["@accessibility"]},{"required":["text"]}]""", false)]
    [InlineData("oneOf", """[{"required":["@accessibility"]},{"required":["text"]}]""", false)]
    [InlineData("anyOf", """[{"required":["@accessibility"]},{"required":["@metadata"]},false]""", true)]
    [InlineData("oneOf", """[{"required":["@accessibility"]},{"allOf":[{"required":["text","@metadata"]}]}]""", true)]
    public void Build_StaticOnlyAlternatives_RefusesOnlyWhenEveryAlternativeNeedsOmittedProperty(string keyword, string alternatives, bool refused)
    {
        // Arrange
        Catalog catalog = Catalog.FromJson($$$$"""
            {"catalogId":"urn:choice","protocolVersion":"1.0","components":{
             "Note":{"type":"object","{{{{keyword}}}}":{{{{alternatives}}}},"properties":{"component":{"const":"Note"},"text":{"type":"string"}},"required":["component"]}}}
            """);
        A2UIPromptBuilder builder = new([catalog]) { StaticOnly = true };

        // Act
        Action act = () => builder.Build();

        // Assert
        if (refused)
        {
            act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("component 'Note' that requires '@accessibility'");
        }
        else
        {
            act.ShouldNotThrow();
        }
    }

    /// <summary>
    /// Proves that an example using the legacy bare spelling of an omitted envelope property is refused, inline in
    /// createSurface and in a later updateComponents.
    /// </summary>
    /// <param name="property">The bare property.</param>
    /// <param name="value">Its JSON value.</param>
    /// <param name="inUpdate">Whether the component comes in updateComponents rather than inline.</param>
    [Theory]
    [InlineData("accessibility", """{"label":"greeting"}""", false)]
    [InlineData("metadata", "{}", false)]
    [InlineData("accessibility", """{"label":"greeting"}""", true)]
    [InlineData("metadata", "{}", true)]
    public void Build_StaticOnlyExampleUsesLegacyEnvelopeName_Throws(string property, string value, bool inUpdate)
    {
        // Arrange
        string text = $$"""{"id":"root","component":"Text","text":"Hi","{{property}}":{{value}}}""";
        List<JsonObject> example = inUpdate
            ?
            [
                JsonNode.Parse("""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static"}}""")!.AsObject(),
                JsonNode.Parse($$$"""{"version":"1.0","updateComponents":{"surfaceId":"main","components":[{{{text}}}]}}""")!.AsObject(),
            ]
            : [JsonNode.Parse($$$"""{"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","components":[{{{text}}}]}}""")!.AsObject()];
        A2UIPromptBuilder builder = new([StaticCatalog()]) { AllowedMessages = s_staticMessages, StaticOnly = true };
        builder.Examples.Add(example);

        // Act
        Action act = () => builder.Build();

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe($"Example 1 uses '{property}', which StaticOnly leaves out of the prompt.");
    }

    /// <summary>
    /// Proves that a component's own properties named metadata and accessibility stay usable, since the renderer reads
    /// them as properties rather than as the envelope.
    /// </summary>
    [Fact]
    public void Build_StaticOnlyExampleUsesOwnPropertiesNamedLikeEnvelope_IsWritten()
    {
        // Arrange
        Catalog catalog = Catalog.FromJson("""
            {"catalogId":"urn:tagged","protocolVersion":"1.0","components":{
             "Tag":{"type":"object","properties":{"component":{"const":"Tag"},"metadata":{"type":"string"},"accessibility":{"type":"string"}},"required":["component"]}}}
            """);
        JsonObject example = JsonNode.Parse("""
            {"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:tagged","components":[{"id":"root","component":"Tag","metadata":"v2","accessibility":"high"}]}}
            """)!.AsObject();
        A2UIPromptBuilder builder = new([catalog]) { AllowedMessages = s_staticMessages, StaticOnly = true };
        builder.Examples.Add([example]);

        // Act
        string prompt = builder.Build();

        // Assert
        prompt.ShouldContain("\"metadata\":\"v2\",\"accessibility\":\"high\"");
    }

    /// <summary>
    /// Proves that a builder with no catalog is refused.
    /// </summary>
    [Fact]
    public void Constructor_NoCatalog_Throws()
    {
        // Arrange
        Catalog[] catalogs = [];

        // Act
        Action act = () => _ = new A2UIPromptBuilder(catalogs);

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    /// <summary>
    /// Proves that two catalogs with the same id are refused.
    /// </summary>
    [Fact]
    public void Constructor_DuplicateCatalogIds_Throws()
    {
        // Arrange
        Catalog[] catalogs = [new Catalog("urn:a", [], []), new Catalog("urn:a", [], [])];

        // Act
        Action act = () => _ = new A2UIPromptBuilder(catalogs);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldContain("urn:a");
    }

    /// <summary>
    /// Proves that a catalog for another protocol version is refused.
    /// </summary>
    [Fact]
    public void Constructor_OtherProtocolVersion_Throws()
    {
        // Arrange
        Catalog[] catalogs = [new Catalog("urn:a", [], [], protocolVersion: "0.9")];

        // Act
        Action act = () => _ = new A2UIPromptBuilder(catalogs);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldContain("0.9");
    }

    /// <summary>
    /// Returns a catalog whose components take only literal values, like an app that shows static answers.
    /// </summary>
    private static Catalog StaticCatalog() => Catalog.FromJson("""
        {"catalogId":"urn:static","protocolVersion":"1.0","components":{
         "Text":{"type":"object","properties":{"component":{"const":"Text"},"text":{"type":"string"}},"required":["component","text"]},
         "Column":{"type":"object","properties":{"component":{"const":"Column"},"children":{"$ref":"common_types.json#/$defs/ChildList"}},"required":["component","children"]}}}
        """);

    /// <summary>
    /// Returns an example that draws a column with one text on the static catalog.
    /// </summary>
    private static JsonObject StaticExample() => JsonNode.Parse("""
        {"version":"1.0","createSurface":{"surfaceId":"main","catalogId":"urn:static","components":[
         {"id":"root","component":"Column","children":["greeting"]},{"id":"greeting","component":"Text","text":"Hello"}]}}
        """)!.AsObject();

    /// <summary>
    /// Returns the JSON of a schema section of the prompt, or null when the prompt has no such section.
    /// </summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="title">The section's title, without <c>###</c> and the colon.</param>
    private static JsonObject? Section(string prompt, string title)
    {
        string heading = $"### {title}:\n";
        int start = prompt.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += heading.Length;
        int end = prompt.IndexOf('\n', start);
        return JsonNode.Parse(prompt[start..end])!.AsObject();
    }

    /// <summary>
    /// Matches a Markdown JSON code fence and captures its content.
    /// </summary>
    [GeneratedRegex("```json\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex JsonFence();

    /// <summary>
    /// Matches a <c>$ref</c> to a common type and captures the type's name.
    /// </summary>
    [GeneratedRegex("\"\\$ref\":\"common_types\\.json#/\\$defs/([A-Za-z0-9_]+)\"")]
    private static partial Regex CommonRef();
}
