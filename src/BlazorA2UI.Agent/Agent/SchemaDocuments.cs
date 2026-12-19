using BlazorA2UI.Catalogs;
using BlazorA2UI.Evaluation;

namespace BlazorA2UI.Agent;

/// <summary>
/// The A2UI v1.0 protocol schemas a prompt shows the model, and the pruning that keeps only what it needs.
/// </summary>
internal static class SchemaDocuments
{
    /// <summary>
    /// The prefix of a reference to a definition in the same document.
    /// </summary>
    private const string LocalRefPrefix = "#/$defs/";

    /// <summary>
    /// The prefix of a reference to a definition in <c>common_types.json</c>.
    /// </summary>
    private const string CommonRefPrefix = "common_types.json#/$defs/";

    /// <summary>
    /// The embedded <c>agent_to_renderer.json</c>, parsed once.
    /// </summary>
    private static readonly Lazy<JsonObject> s_agentToRenderer =
        new(() => Load(typeof(SchemaDocuments).Assembly, "BlazorA2UI.Agent.Schemas.agent_to_renderer.json"));

    /// <summary>
    /// The core's embedded <c>common_types.json</c>, parsed once.
    /// </summary>
    private static readonly Lazy<JsonObject> s_commonTypes =
        new(() => Load(typeof(Catalog).Assembly, "BlazorA2UI.Schemas.common_types.json"));

    /// <summary>
    /// The properties of <c>createSurface</c> that a static UI never uses: the data model and the metadata.
    /// </summary>
    internal static readonly string[] s_staticSurfaceProperties = ["dataModel", "sendDataModel", "metadata"];

    /// <summary>
    /// The envelope properties of a component that a static UI never uses: the accessibility attributes, whose label
    /// and description are dynamic values, and the metadata.
    /// </summary>
    internal static readonly string[] s_staticComponentProperties = ["@accessibility", "@metadata"];

    /// <summary>
    /// Returns a copy of the agent-to-renderer schema that admits only the allowed messages, without the definitions
    /// only the removed messages use.
    /// </summary>
    /// <param name="allowed">The messages to keep.</param>
    /// <param name="staticOnly">
    /// Whether to leave out of <c>createSurface</c> the properties a static UI never uses, and describe it without them.
    /// </param>
    public static JsonObject AgentToRenderer(A2UIAgentMessages allowed, bool staticOnly)
    {
        JsonObject schema = (JsonObject)s_agentToRenderer.Value.DeepClone();
        if (staticOnly)
        {
            // The published schema describes the createSurface envelope under CreateSurfaceMessage. Its description
            // offers the data model, so a static prompt replaces it.
            JsonObject createSurface = (JsonObject)schema["$defs"]!["CreateSurfaceMessage"]!["properties"]!["createSurface"]!;
            createSurface["description"] = StaticInstructions.CreateSurface((allowed & A2UIAgentMessages.UpdateComponents) != 0);
            JsonObject properties = (JsonObject)createSurface["properties"]!;
            foreach (string name in s_staticSurfaceProperties)
            {
                properties.Remove(name);
            }
        }

        HashSet<string> kept = new(StringComparer.Ordinal);
        foreach ((A2UIAgentMessages message, string _, string definition) in AgentMessageNames.s_all)
        {
            if ((allowed & message) != 0)
            {
                kept.Add(definition);
            }
        }

        JsonArray oneOf = [];
        foreach (JsonNode? option in (JsonArray)schema["oneOf"]!)
        {
            // Every option of the published schema is a local reference to a message definition.
            string target = A2UIValues.AsString(option!["$ref"])!.Substring(LocalRefPrefix.Length);
            if (kept.Contains(target))
            {
                oneOf.Add(option.DeepClone());
            }
        }

        schema["oneOf"] = oneOf;
        KeepReachable((JsonObject)schema["$defs"]!, oneOf, LocalRefPrefix);
        return schema;
    }

    /// <summary>
    /// Returns a copy of the common types schema with only the definitions that the given documents reference,
    /// directly or through other common types, or null when they reference none.
    /// </summary>
    /// <param name="documents">The documents shown with it: the agent-to-renderer schema and the catalogs.</param>
    /// <param name="staticOnly">
    /// Whether to leave out of <c>ComponentCommon</c> the properties a static UI never uses, so the definitions only they
    /// reference drop out too.
    /// </param>
    public static JsonObject? CommonTypes(IEnumerable<JsonNode> documents, bool staticOnly)
    {
        HashSet<string> roots = new(StringComparer.Ordinal);
        foreach (JsonNode document in documents)
        {
            CollectRefs(document, CommonRefPrefix, roots, 0);
        }

        if (roots.Count == 0)
        {
            return null;
        }

        JsonObject schema = (JsonObject)s_commonTypes.Value.DeepClone();
        JsonObject defs = (JsonObject)schema["$defs"]!;
        if (staticOnly)
        {
            // The published common types define ComponentCommon with a properties object.
            JsonObject properties = (JsonObject)defs["ComponentCommon"]!["properties"]!;
            foreach (string name in s_staticComponentProperties)
            {
                properties.Remove(name);
            }
        }

        HashSet<string> reachable = Closure(defs, roots, LocalRefPrefix);
        foreach (string name in defs.Select(p => p.Key).ToList())
        {
            if (!reachable.Contains(name))
            {
                defs.Remove(name);
            }
        }

        return schema;
    }

    /// <summary>
    /// Removes the definitions that nothing reachable from <paramref name="roots"/> references.
    /// </summary>
    /// <param name="defs">The definitions, changed in place.</param>
    /// <param name="roots">The schema parts that are kept.</param>
    /// <param name="prefix">The reference prefix of a definition in <paramref name="defs"/>.</param>
    private static void KeepReachable(JsonObject defs, JsonNode roots, string prefix)
    {
        HashSet<string> start = new(StringComparer.Ordinal);
        CollectRefs(roots, prefix, start, 0);
        HashSet<string> reachable = Closure(defs, start, prefix);
        foreach (string name in defs.Select(p => p.Key).ToList())
        {
            if (!reachable.Contains(name))
            {
                defs.Remove(name);
            }
        }
    }

    /// <summary>
    /// Returns the definitions reachable from a set of names, following references between definitions.
    /// </summary>
    /// <param name="defs">The definitions.</param>
    /// <param name="start">The names to start from.</param>
    /// <param name="prefix">The reference prefix of a definition in <paramref name="defs"/>.</param>
    private static HashSet<string> Closure(JsonObject defs, HashSet<string> start, string prefix)
    {
        HashSet<string> reachable = new(StringComparer.Ordinal);
        Queue<string> queue = new(start);
        while (queue.TryDequeue(out string? name))
        {
            if (!reachable.Add(name) || defs[name] is not { } definition)
            {
                continue;
            }

            HashSet<string> found = new(StringComparer.Ordinal);
            CollectRefs(definition, prefix, found, 0);
            foreach (string next in found)
            {
                queue.Enqueue(next);
            }
        }

        return reachable;
    }

    /// <summary>
    /// Collects the names of the definitions that <c>$ref</c> values with a prefix point to.
    /// </summary>
    /// <param name="node">The schema part to search.</param>
    /// <param name="prefix">The reference prefix.</param>
    /// <param name="names">Receives the names.</param>
    /// <param name="depth">The nesting depth; schemas deeper than 128 levels are not searched further.</param>
    private static void CollectRefs(JsonNode? node, string prefix, HashSet<string> names, int depth)
    {
        if (depth > 128)
        {
            return;
        }

        switch (node)
        {
            case JsonObject obj:
                foreach ((string key, JsonNode? value) in obj)
                {
                    if (key == "$ref" && A2UIValues.AsString(value) is { } target && target.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        names.Add(target[prefix.Length..]);
                    }
                    else
                    {
                        CollectRefs(value, prefix, names, depth + 1);
                    }
                }

                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    CollectRefs(item, prefix, names, depth + 1);
                }

                break;
        }
    }

    /// <summary>
    /// Reads an embedded JSON schema.
    /// </summary>
    /// <exception cref="InvalidOperationException">The resource is missing.</exception>
    /// <param name="assembly">The assembly that embeds it.</param>
    /// <param name="name">The resource name.</param>
    private static JsonObject Load(System.Reflection.Assembly assembly, string name)
    {
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The embedded schema '{name}' is missing.");
        return (JsonObject)JsonNode.Parse(stream)!;
    }
}
