using BlazorA2UI.Catalogs;

namespace BlazorA2UI.Agent;

/// <summary>
/// The text a prompt with <see cref="A2UIPromptBuilder.StaticOnly"/> uses in place of parts of the protocol schema and of
/// the basic catalog's instructions that describe a data model.
/// </summary>
internal static class StaticInstructions
{
    /// <summary>
    /// The basic catalog's instructions as its published document has them, read once, to tell them from a catalog's own.
    /// </summary>
    private static readonly Lazy<string?> s_basicInstructions = new(() => BasicCatalog.Create().Instructions);

    /// <summary>
    /// The basic catalog's instructions for static UI: the published layout and hierarchy guidance, with examples that
    /// use only literal values and no data model.
    /// </summary>
    internal const string Basic = """
        For layout, use the Row and Column components to organize other components.

        ## Catalog Guidelines

        1. Static Content: Write every property as a literal value. Do not use data bindings such as {"@path": "/name"}, function calls or list templates, and do not send a data model.

        2. Strict Hierarchy: You must strictly adhere to the requested component nesting and hierarchy. If the prompt specifies that a component is 'inside' or 'contained in' another component, you MUST place it as a child of that specific component, not as a sibling or in a different container.

        ## Examples

        Example 1: Static card
        ```json
        [
          {
            "version": "1.0",
            "createSurface": {
              "surfaceId": "main",
              "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
              "components": [
                {
                  "id": "root",
                  "component": "Card",
                  "child": "content"
                },
                {
                  "id": "content",
                  "component": "Column",
                  "children": ["title", "details"]
                },
                {
                  "id": "title",
                  "component": "Text",
                  "text": "Booking confirmed"
                },
                {
                  "id": "details",
                  "component": "Text",
                  "text": "A table for two on Friday at 7 PM.",
                  "variant": "caption"
                }
              ]
            }
          }
        ]
        ```

        Example 2: Static list
        ```json
        [
          {
            "version": "1.0",
            "createSurface": {
              "surfaceId": "main",
              "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
              "components": [
                {
                  "id": "root",
                  "component": "List",
                  "children": ["first", "second"]
                },
                {
                  "id": "first",
                  "component": "Text",
                  "text": "Poodle"
                },
                {
                  "id": "second",
                  "component": "Text",
                  "text": "Labrador"
                }
              ]
            }
          }
        ]
        ```
        """;

    /// <summary>
    /// Returns the instructions a static prompt writes for a catalog: <see cref="Basic"/> for the basic catalog with its
    /// published instructions, and the catalog's own instructions otherwise.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    internal static string? For(Catalog catalog) =>
        catalog.CatalogId == BasicCatalog.CatalogId && catalog.Instructions is { } instructions && instructions == s_basicInstructions.Value
            ? Basic
            : catalog.Instructions;

    /// <summary>
    /// Returns the description of <c>createSurface</c> for static UI: the published description without the data model.
    /// </summary>
    /// <param name="updateComponents">Whether the prompt allows <c>updateComponents</c>, so the components may come later.</param>
    internal static string CreateSurface(bool updateComponents) => updateComponents
        ? "Signals the renderer to create a new surface and begin rendering it. Creating a surface implicitly instantiates the canonical 'Surface' container component ('common_types.json#/$defs/Surface') with 'child': 'root'. It is an error to try to create a surface with an existing ID without first deleting it; surfaceId MUST be globally unique for the renderer's lifetime. The component tree may be provided inline via 'components', or sent later in 'updateComponents' messages for the same surfaceId."
        : "Signals the renderer to create a new surface and begin rendering it. Creating a surface implicitly instantiates the canonical 'Surface' container component ('common_types.json#/$defs/Surface') with 'child': 'root'. It is an error to try to create a surface with an existing ID without first deleting it; surfaceId MUST be globally unique for the renderer's lifetime. Provide the component tree inline via 'components'.";
}
