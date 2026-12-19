using System.Text;
using System.Text.Json;
using BlazorA2UI.Catalogs;
using BlazorA2UI.Evaluation;
using BlazorA2UI.Processing;

namespace BlazorA2UI.Agent;

/// <summary>
/// Writes the part of a system prompt that teaches a model to answer with A2UI: the rules for A2UI JSON blocks, the
/// protocol and catalog schemas, the catalogs' instructions and optional examples.
/// </summary>
/// <remarks>
/// <para>
/// The schemas are the published v1.0 schemas, cut down to what the prompt needs. The agent-to-renderer schema keeps
/// only <see cref="AllowedMessages"/>; the common types keep only the definitions the catalogs and messages use; and
/// <c>agentOnly</c> functions are left out of the catalogs, since UI the model writes may never call them.
/// </para>
/// <para>
/// Read the answer with <see cref="A2UIResponseParser"/> or <see cref="A2UIResponseStream"/>, which understand the same
/// block format.
/// </para>
/// </remarks>
public sealed class A2UIPromptBuilder
{
    /// <summary>
    /// The line that opens the schema section.
    /// </summary>
    public const string SchemaBlockStart = "---BEGIN A2UI JSON SCHEMA---";

    /// <summary>
    /// The line that closes the schema section.
    /// </summary>
    public const string SchemaBlockEnd = "---END A2UI JSON SCHEMA---";

    /// <summary>
    /// Compact JSON with no escaping beyond what JSON needs, so the schemas read naturally and cost fewer tokens.
    /// </summary>
    private static readonly JsonSerializerOptions s_compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The catalogs, in the order the prompt lists them.
    /// </summary>
    private readonly List<Catalog> _catalogs = [];

    /// <summary>
    /// Creates a builder for the given catalogs.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="catalogs"/> or one of its catalogs is null.</exception>
    /// <exception cref="ArgumentException">There is no catalog, two share an id, or one is not for A2UI 1.0.</exception>
    /// <param name="catalogs">The catalogs the model may use, in the order the prompt lists them.</param>
    public A2UIPromptBuilder(IEnumerable<Catalog> catalogs)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (Catalog catalog in catalogs)
        {
            ArgumentNullException.ThrowIfNull(catalog, nameof(catalogs));
            if (!ids.Add(catalog.CatalogId))
            {
                throw new ArgumentException($"Two catalogs have the id '{catalog.CatalogId}'.", nameof(catalogs));
            }

            if (catalog.ProtocolVersion != A2UIProtocol.Version)
            {
                throw new ArgumentException($"Catalog '{catalog.CatalogId}' is for A2UI {catalog.ProtocolVersion}, not {A2UIProtocol.Version}.", nameof(catalogs));
            }

            _catalogs.Add(catalog);
        }

        if (_catalogs.Count == 0)
        {
            throw new ArgumentException("The prompt needs at least one catalog.", nameof(catalogs));
        }
    }

    /// <summary>
    /// Gets the messages the model may write. The default is <see cref="A2UIAgentMessages.Ui"/>.
    /// </summary>
    public A2UIAgentMessages AllowedMessages { get; init; } = A2UIAgentMessages.Ui;

    /// <summary>
    /// Gets a value indicating whether the prompt describes only static UI, which has no data model and no
    /// accessibility attributes or metadata. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When set, the schemas leave out <c>dataModel</c>, <c>sendDataModel</c> and <c>metadata</c> from
    /// <c>createSurface</c>, and <c>@accessibility</c> and <c>@metadata</c> from <c>ComponentCommon</c>. The common types
    /// are then pruned to what is left, so <c>AccessibilityAttributes</c>, <c>Extensions</c>, and the data bindings,
    /// dynamic values and function calls that only they reference drop out, unless a catalog's components reference
    /// them. The description of <c>createSurface</c> no longer offers a data model, and the basic catalog's published
    /// instructions, whose examples set one, are replaced by a static version; other catalogs keep their instructions.
    /// It suits a prompt whose <see cref="AllowedMessages"/> are <c>createSurface</c> and <c>updateComponents</c>.
    /// </para>
    /// <para>
    /// Only the prompt changes. <see cref="A2UIMessageValidator"/> and the renderer still read the full schemas, so a
    /// message that uses a property left out is still accepted.
    /// </para>
    /// </remarks>
    public bool StaticOnly { get; init; }

    /// <summary>
    /// Gets the few-shot examples: each is the list of messages of one A2UI JSON block. They are checked with
    /// <see cref="A2UIMessageValidator"/> against the catalogs when the prompt is built.
    /// </summary>
    public IList<IReadOnlyList<JsonObject>> Examples { get; } = [];

    /// <summary>
    /// Gets the workflow rules the prompt starts with, which describe the block format the parsers read.
    /// </summary>
    public string Rules => BuildRules(AllowedMessages);

    /// <summary>
    /// Writes the prompt section.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AllowedMessages"/> is empty, an example fails validation, a catalog has a component that its
    /// document does not describe, so the model could not learn it, or, with <see cref="StaticOnly"/>, a catalog
    /// component requires or an example uses a property the setting leaves out.
    /// </exception>
    /// <returns>The text to add to the system prompt.</returns>
    public string Build()
    {
        if ((AllowedMessages & A2UIAgentMessages.All) == A2UIAgentMessages.None)
        {
            throw new InvalidOperationException("The prompt needs at least one allowed message.");
        }

        JsonObject agentToRenderer = SchemaDocuments.AgentToRenderer(AllowedMessages, StaticOnly);
        List<JsonObject> catalogDocuments = [.. _catalogs.Select(c => CatalogDocument(c, StaticOnly))];
        JsonObject? commonTypes = SchemaDocuments.CommonTypes([agentToRenderer, .. catalogDocuments], StaticOnly);

        StringBuilder prompt = new();
        prompt.Append(BuildRules(AllowedMessages)).Append('\n');
        prompt.Append('\n').Append(SchemaBlockStart).Append("\n\n");
        prompt.Append("### Agent to Renderer Schema:\n").Append(agentToRenderer.ToJsonString(s_compact)).Append("\n\n");
        if (commonTypes is not null)
        {
            prompt.Append("### Common Types Schema:\n").Append(commonTypes.ToJsonString(s_compact)).Append("\n\n");
        }

        foreach (JsonObject document in catalogDocuments)
        {
            prompt.Append("### Catalog Schema:\n").Append(document.ToJsonString(s_compact)).Append("\n\n");
        }

        prompt.Append(SchemaBlockEnd).Append('\n');
        foreach (Catalog catalog in _catalogs)
        {
            string? instructions = StaticOnly ? StaticInstructions.For(catalog) : catalog.Instructions;
            if (!string.IsNullOrWhiteSpace(instructions))
            {
                prompt.Append("\n### Instructions for catalog ").Append(catalog.CatalogId).Append(":\n").Append(instructions.Trim()).Append('\n');
            }
        }

        if (Examples.Count > 0)
        {
            prompt.Append("\n### Examples:\n");
            for (int i = 0; i < Examples.Count; i++)
            {
                prompt.Append('\n').Append(ExampleBlock(i)).Append('\n');
            }
        }

        return prompt.ToString();
    }

    /// <summary>
    /// Writes the workflow rules for a set of allowed messages.
    /// </summary>
    /// <param name="allowed">The messages the model may write.</param>
    private static string BuildRules(A2UIAgentMessages allowed)
    {
        List<string> names = [];
        foreach ((A2UIAgentMessages message, string key, string _) in AgentMessageNames.s_all)
        {
            if ((allowed & message) != 0)
            {
                names.Add(key);
            }
        }

        string rules = $"""
            Your response can contain A2UI JSON blocks, which the client renders as a user interface. Follow these rules:
            - Wrap each A2UI JSON block in literal {A2UIResponseParser.OpenTag} and {A2UIResponseParser.CloseTag} tags. Always write both tags. Do not wrap the tags in backticks, and do not replace them with a Markdown code fence such as ```json.
            - You can write conversational text before, between and after the blocks.
            - The content of each block MUST be a JSON array of A2UI messages. Each message MUST follow the A2UI JSON schema below and include "version": "{A2UIProtocol.Version}".
            - Use only these messages: {string.Join(", ", names)}.
            - Use only the components and functions that the catalog schemas below define.
            """;

        // The parser refuses a component whose id is not a UAX #31 identifier; the common types schema does not say so.
        // Both createSurface and updateComponents can carry components.
        if ((allowed & (A2UIAgentMessages.CreateSurface | A2UIAgentMessages.UpdateComponents)) != 0)
        {
            rules += """

                - Each component id MUST be a Unicode identifier (UAX #31): a letter or an underscore, then letters, digits or underscores. Write "card_1", not "card-1". A hyphen or a space makes the block invalid.
                """;
        }

        return rules;
    }

    /// <summary>
    /// Returns the schema document of a catalog as the prompt shows it: its own document, with the functions it
    /// declares in code added, its <c>agentOnly</c> functions left out, and its instructions left out when the catalog has
    /// its own, since the prompt writes those after the schema section. A document's instructions stay in when the catalog
    /// has none, so they are not lost.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The catalog has a component its document does not describe, or, with <paramref name="staticOnly"/>, a component
    /// that requires a property a static UI leaves out.
    /// </exception>
    /// <param name="catalog">The catalog.</param>
    /// <param name="staticOnly">Whether the prompt describes only static UI.</param>
    private static JsonObject CatalogDocument(Catalog catalog, bool staticOnly)
    {
        JsonObject document = catalog.Document?.DeepClone().AsObject() ?? new JsonObject();
        if (!string.IsNullOrWhiteSpace(catalog.Instructions))
        {
            document.Remove("instructions");
        }

        document["catalogId"] = catalog.CatalogId;
        document["protocolVersion"] = catalog.ProtocolVersion;
        JsonObject components = document["components"] as JsonObject ?? new JsonObject();
        foreach (string name in catalog.Components.Keys)
        {
            if (!components.ContainsKey(name))
            {
                throw new InvalidOperationException(
                    $"Catalog '{catalog.CatalogId}' has a component '{name}' that its document does not describe, so the prompt cannot teach it. Load the catalog from a document that describes it.");
            }

            if (staticOnly && RequiredStaticProperty(catalog.Components[name], document, components[name]) is { } property)
            {
                throw new InvalidOperationException(
                    $"Catalog '{catalog.CatalogId}' has a component '{name}' that requires '{property}', which {nameof(StaticOnly)} leaves out of the prompt.");
            }
        }

        document["components"] = components;
        JsonObject functions = document["functions"] as JsonObject ?? new JsonObject();
        foreach (string name in functions.Where(p => p.Value?["allowedCallers"] is JsonValue callers && A2UIValues.AsString(callers) == "agentOnly").Select(p => p.Key).ToList())
        {
            functions.Remove(name);
        }

        foreach (FunctionDefinition function in catalog.Functions.Values)
        {
            if (function.AllowedCallers == AllowedCallers.AgentOnly)
            {
                functions.Remove(function.Name);
            }
            else if (functions[function.Name] is JsonObject entry)
            {
                MergeFunction(entry, function);
            }
            else
            {
                functions[function.Name] = FunctionSchema(function);
            }
        }

        if (functions.Count > 0)
        {
            document["functions"] = functions;
        }
        else
        {
            document.Remove("functions");
        }

        return document;
    }

    /// <summary>
    /// Returns the first component envelope property a static UI leaves out that a component requires, either in its
    /// definition in the catalog, which <see cref="Catalog.Extend"/> may have replaced, or in its schema in the document;
    /// or null when it requires none.
    /// </summary>
    /// <param name="definition">The component's definition in the catalog.</param>
    /// <param name="document">The catalog's document, against which local references resolve.</param>
    /// <param name="schema">The component's schema in the document.</param>
    private static string? RequiredStaticProperty(ComponentDefinition definition, JsonObject document, JsonNode? schema)
    {
        foreach (string name in SchemaDocuments.s_staticComponentProperties)
        {
            if (definition.Required.Contains(name))
            {
                return name;
            }
        }

        return SchemaRequiredStaticProperty(document, schema, new HashSet<string>(StringComparer.Ordinal), 0);
    }

    /// <summary>
    /// Returns the first component envelope property a static UI leaves out that every instance of a schema must have,
    /// or null when an instance can do without them. It follows <c>required</c>, local <c>$ref</c>s and <c>allOf</c>, where
    /// any part's requirement counts, and <c>anyOf</c> and <c>oneOf</c>, where it counts only when every alternative that
    /// can match has one.
    /// </summary>
    /// <param name="document">The catalog's document, against which local references resolve.</param>
    /// <param name="schema">The schema to search.</param>
    /// <param name="following">The local references being followed, so a cycle is not followed again.</param>
    /// <param name="depth">The nesting depth; schemas deeper than 128 levels are not searched further.</param>
    private static string? SchemaRequiredStaticProperty(JsonObject document, JsonNode? schema, HashSet<string> following, int depth)
    {
        if (depth > 128 || schema is not JsonObject obj)
        {
            return null;
        }

        if (obj["required"] is JsonArray required)
        {
            foreach (JsonNode? item in required)
            {
                if (A2UIValues.AsString(item) is { } name && Array.IndexOf(SchemaDocuments.s_staticComponentProperties, name) >= 0)
                {
                    return name;
                }
            }
        }

        if (A2UIValues.AsString(obj["$ref"]) is { } reference && reference.StartsWith('#') && following.Add(reference))
        {
            string? found = SchemaRequiredStaticProperty(document, LocalTarget(document, reference), following, depth + 1);
            following.Remove(reference);
            if (found is not null)
            {
                return found;
            }
        }

        if (obj["allOf"] is JsonArray parts)
        {
            foreach (JsonNode? part in parts)
            {
                if (SchemaRequiredStaticProperty(document, part, following, depth + 1) is { } name)
                {
                    return name;
                }
            }
        }

        foreach (string keyword in (ReadOnlySpan<string>)["anyOf", "oneOf"])
        {
            if (obj[keyword] is JsonArray alternatives && EveryAlternativeRequires(document, alternatives, following, depth) is { } name)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the first omitted envelope property that every alternative able to match requires, or null when one of
    /// them requires none or none can match. A <see langword="false"/> schema matches nothing, so it is not counted.
    /// </summary>
    /// <param name="document">The catalog's document, against which local references resolve.</param>
    /// <param name="alternatives">The branches of an <c>anyOf</c> or <c>oneOf</c>.</param>
    /// <param name="following">The local references being followed.</param>
    /// <param name="depth">The nesting depth of the schema that holds the branches.</param>
    private static string? EveryAlternativeRequires(JsonObject document, JsonArray alternatives, HashSet<string> following, int depth)
    {
        string? first = null;
        foreach (JsonNode? alternative in alternatives)
        {
            if (alternative is JsonValue value && value.TryGetValue(out bool matches) && !matches)
            {
                continue;
            }

            if (SchemaRequiredStaticProperty(document, alternative, following, depth + 1) is not { } name)
            {
                return null;
            }

            first ??= name;
        }

        return first;
    }

    /// <summary>
    /// Returns the part of a catalog document that a local <c>$ref</c> such as <c>#/$defs/Labelled</c> points to, or null
    /// when it points to nothing.
    /// </summary>
    /// <param name="document">The catalog's document.</param>
    /// <param name="reference">The reference, starting with <c>#</c>.</param>
    private static JsonNode? LocalTarget(JsonObject document, string reference)
    {
        JsonNode? node = document;
        foreach (string segment in reference[1..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string key = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            node = node switch
            {
                JsonObject obj => obj[key],
                JsonArray array when int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index) && index < array.Count => array[index],
                _ => null,
            };
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    /// <summary>
    /// Returns the first property a static UI leaves out that a message uses, or null when it uses none: on
    /// <c>createSurface</c>, or on a component that <c>createSurface</c> or <c>updateComponents</c> carries, in either
    /// the <c>@</c> spelling or the legacy bare one the renderer reads as the same envelope property.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="surfaceCatalogs">
    /// The catalog id of each surface the example created so far, updated when <paramref name="message"/> creates one.
    /// </param>
    private string? StaticPropertyUsed(JsonObject message, Dictionary<string, string> surfaceCatalogs)
    {
        JsonNode? components;
        string? catalogId;
        if (message["createSurface"] is JsonObject surface)
        {
            foreach (string name in SchemaDocuments.s_staticSurfaceProperties)
            {
                if (surface.ContainsKey(name))
                {
                    return $"createSurface.{name}";
                }
            }

            catalogId = A2UIValues.AsString(surface["catalogId"]);
            if (A2UIValues.AsString(surface["surfaceId"]) is { } surfaceId && catalogId is not null)
            {
                surfaceCatalogs[surfaceId] = catalogId;
            }

            components = surface["components"];
        }
        else if (message["updateComponents"] is JsonObject update)
        {
            catalogId = A2UIValues.AsString(update["surfaceId"]) is { } surfaceId ? surfaceCatalogs.GetValueOrDefault(surfaceId) : null;
            components = update["components"];
        }
        else
        {
            return null;
        }

        if (components is not JsonArray list)
        {
            return null;
        }

        foreach (JsonNode? component in list)
        {
            if (component is not JsonObject properties)
            {
                continue;
            }

            foreach (string name in SchemaDocuments.s_staticComponentProperties)
            {
                if (properties.ContainsKey(name))
                {
                    return name;
                }

                string legacy = name[1..];
                if (properties.ContainsKey(legacy) && ComponentParser.IsEnvelopeKey(Definition(properties, catalogId), legacy))
                {
                    return legacy;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the catalog definition of an example's component, from the catalog its <c>@catalogId</c> names, else
    /// the surface's catalog, else the first catalog that has its type; or null when no catalog has it.
    /// </summary>
    /// <param name="component">The component as the example writes it.</param>
    /// <param name="surfaceCatalogId">The catalog id of the component's surface, or null when it is not known.</param>
    private ComponentDefinition? Definition(JsonObject component, string? surfaceCatalogId)
    {
        if (A2UIValues.AsString(component["component"]) is not { } type)
        {
            return null;
        }

        string? catalogId = A2UIValues.AsString(component["@catalogId"]) ?? surfaceCatalogId;
        foreach (Catalog catalog in _catalogs)
        {
            if (catalog.CatalogId == catalogId && catalog.Components.TryGetValue(type, out ComponentDefinition? definition))
            {
                return definition;
            }
        }

        foreach (Catalog catalog in _catalogs)
        {
            if (catalog.Components.TryGetValue(type, out ComponentDefinition? definition))
            {
                return definition;
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the catalog schema of a function declared in code, as a catalog document would declare it.
    /// </summary>
    /// <param name="function">The function.</param>
    private static JsonObject FunctionSchema(FunctionDefinition function)
    {
        JsonObject properties = new() { ["@call"] = new JsonObject { ["const"] = function.Name } };
        if (function.ArgsSchema is { } args)
        {
            properties["args"] = args.DeepClone();
        }

        JsonObject schema = new() { ["type"] = "object" };
        if (function.Description is { } description)
        {
            schema["description"] = description;
        }

        schema["properties"] = properties;
        schema["required"] = new JsonArray("@call");
        schema["returnType"] = function.ReturnType;
        schema["allowedCallers"] = CallersName(function.AllowedCallers);
        if (function.RequiresUserActivation)
        {
            schema["requiresUserActivation"] = true;
        }

        return schema;
    }

    /// <summary>
    /// Updates a function's entry in a catalog document to the catalog's definition of it, which
    /// <see cref="Catalog.Extend"/> may have replaced while keeping the old document. Only what differs is changed, so
    /// the document's other annotations stay.
    /// </summary>
    /// <param name="entry">The function's entry in the document.</param>
    /// <param name="function">The catalog's definition of the function.</param>
    private static void MergeFunction(JsonObject entry, FunctionDefinition function)
    {
        if (A2UIValues.AsString(entry["description"]) != function.Description)
        {
            if (function.Description is { } description)
            {
                entry["description"] = description;
            }
            else
            {
                entry.Remove("description");
            }
        }

        if ((A2UIValues.AsString(entry["returnType"]) ?? "any") != function.ReturnType)
        {
            entry["returnType"] = function.ReturnType;
        }

        if (DocumentCallers(entry) != function.AllowedCallers)
        {
            entry["allowedCallers"] = CallersName(function.AllowedCallers);
        }

        bool activation = entry["requiresUserActivation"] is JsonValue flag && flag.TryGetValue(out bool value) && value;
        if (activation != function.RequiresUserActivation)
        {
            if (function.RequiresUserActivation)
            {
                entry["requiresUserActivation"] = true;
            }
            else
            {
                entry.Remove("requiresUserActivation");
            }
        }

        JsonObject? properties = entry["properties"] as JsonObject;
        if (JsonNode.DeepEquals(properties?["args"], function.ArgsSchema))
        {
            return;
        }

        if (properties is null)
        {
            properties = [];
            entry["properties"] = properties;
        }

        if (function.ArgsSchema is { } args)
        {
            properties["args"] = args.DeepClone();
        }
        else
        {
            properties.Remove("args");
        }
    }

    /// <summary>
    /// Returns who may call a function, as its entry in a catalog document says; an unknown value counts as
    /// renderer-only, as the safest reading.
    /// </summary>
    /// <param name="entry">The function's entry in the document.</param>
    private static AllowedCallers DocumentCallers(JsonObject entry) => A2UIValues.AsString(entry["allowedCallers"]) switch
    {
        "agentOnly" => AllowedCallers.AgentOnly,
        "rendererOrAgent" => AllowedCallers.RendererOrAgent,
        _ => AllowedCallers.RendererOnly,
    };

    /// <summary>
    /// Returns the catalog document's name for who may call a function.
    /// </summary>
    /// <param name="callers">Who may call it.</param>
    private static string CallersName(AllowedCallers callers) => callers switch
    {
        AllowedCallers.RendererOrAgent => "rendererOrAgent",
        AllowedCallers.AgentOnly => "agentOnly",
        _ => "rendererOnly",
    };

    /// <summary>
    /// Checks an example against the catalogs and writes it as an A2UI JSON block.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The example has a message the prompt does not allow, uses a property <see cref="StaticOnly"/> leaves out, or a
    /// renderer would reject it.
    /// </exception>
    /// <param name="index">The example's index.</param>
    private string ExampleBlock(int index)
    {
        IReadOnlyList<JsonObject> messages = Examples[index] ?? throw new InvalidOperationException($"Example {index + 1} is null.");
        using A2UIMessageValidator validator = new(_catalogs);
        Dictionary<string, string> surfaceCatalogs = new(StringComparer.Ordinal);
        JsonArray block = [];
        foreach (JsonObject message in messages)
        {
            string key = message.Select(p => p.Key).FirstOrDefault(k => k != "version") ?? string.Empty;
            if ((AgentMessageNames.FromKey(key) & AllowedMessages) == A2UIAgentMessages.None)
            {
                throw new InvalidOperationException($"Example {index + 1} has a '{key}' message, which the prompt does not allow.");
            }

            if (StaticOnly && StaticPropertyUsed(message, surfaceCatalogs) is { } property)
            {
                throw new InvalidOperationException($"Example {index + 1} uses '{property}', which {nameof(StaticOnly)} leaves out of the prompt.");
            }

            A2UIValidationResult result = validator.Validate(message);
            if (!result.IsValid)
            {
                A2UIErrorReport first = result.Errors[0];
                throw new InvalidOperationException($"Example {index + 1} would be rejected by the renderer: {first.Code}: {first.Message}");
            }

            block.Add(message.DeepClone());
        }

        return $"{A2UIResponseParser.OpenTag}\n{block.ToJsonString(s_compact)}\n{A2UIResponseParser.CloseTag}";
    }
}
