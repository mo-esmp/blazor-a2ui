# Changelog

What changed in each release of the packages `BlazorA2UI.Core`, `BlazorA2UI`, `BlazorA2UI.Agent`
and `BlazorA2UI.Agent.AspNetCore`. The four always carry the same version. Versions follow
[semantic versioning](https://semver.org): from 1.0.0 on, a breaking change to the public API
waits for a new major version, and is listed here as breaking.

## Unreleased

## 1.2.0 (2026-12-19)

A minor release: a new prompt builder setting, `A2UIPromptBuilder.StaticOnly`, shrinks the prompt
for agents that only send static UI. It is off by default, with no breaking change. Update with
`dotnet add package BlazorA2UI` (and the same for the other three packages).

### BlazorA2UI.Agent

- `A2UIPromptBuilder.StaticOnly` leaves out of the prompt the schema a static UI never uses:
  `dataModel`, `sendDataModel` and `metadata` on `createSurface`, `@accessibility` and `@metadata`
  on components, and the common types only those reach (`AccessibilityAttributes`, `Extensions`,
  and the bindings, dynamic values and function calls unless a catalog's components reference
  them). `createSurface` gets a description without the data model, and the basic catalog's
  published instructions, whose examples set a data model, give way to static ones. For a catalog
  whose components take only literal values, with `createSurface` and `updateComponents` allowed,
  the prompt shrinks from 10,224 to 5,629 bytes (45% smaller); for the basic catalog, whose
  components bind values, from 40,296 to 36,766 bytes. `Build` throws if a catalog component
  requires (in its definition, inline or through a local `$ref`, or in every `anyOf` or `oneOf`
  alternative), or an example uses (with or without the `@`), a property the setting leaves out.
  It is off by default, and the default prompt is byte for byte unchanged. The validator still
  reads the full schemas.

## 1.1.2 (2026-12-14)

A patch release: the response parsers now read a block whose JSON lost closers at its end, with no
public API change. Update with `dotnet add package BlazorA2UI` (and the same for the other three
packages).

### BlazorA2UI.Agent

- The response parsers put back closers a model lost. When a `}` or `]` does not match the
  innermost open bracket but matches one further out, the brackets in between close, and once a
  repaired block's JSON has closed, stray closers before its close tag are skipped. In a block
  with its components inline, models often end the last item of the last component's list of
  objects with `}]}}]` where `}]}]}}]` belongs, sometimes followed by stray closers; such a block
  used to be refused whole. A closer that matches no open bracket is still refused, and every
  repaired message is checked as before. A lossless block's `Source` still holds the text as the
  model wrote it.

## 1.1.1 (2026-12-14)

A patch release: the prompt now tells the model the component id rule, with no public API change.
Update with `dotnet add package BlazorA2UI` (and the same for the other three packages).

### BlazorA2UI.Agent

- When `createSurface` or `updateComponents` is allowed, the prompt's rules say that a component id
  must be a Unicode identifier (UAX #31): a letter or an underscore, then letters, digits or
  underscores, the rule the parser already enforces. A model that wrote ids such as `card-1` had
  its whole block refused without having been told why.

## 1.1.0 (2026-12-14)

A minor release: it adds lossless reading to the response parser, writes a catalog's instructions
once in the prompt, and fixes bugs in the parser and the formatting functions, with no breaking
change. Update with `dotnet add package BlazorA2UI` (and the same for the other three packages).

### BlazorA2UI.Core

- Formatting functions (`formatNumber`, `formatCurrency`, `formatDate`, `pluralize`) still format
  with `en-US` when the culture given or current is the invariant one, but keep the invariant
  culture where `en-US` does not exist. An app built with `InvariantGlobalization` no longer throws
  `CultureNotFoundException` when it creates the basic catalog; every other app formats as before.

### BlazorA2UI.Agent

- **Lossless reading.** `A2UIResponseParserOptions.Lossless` makes `A2UIResponseStream` and
  `A2UIResponseParser.Parse` keep the answer's text exactly as written and return each block whole,
  once it closes, as an `A2UIBlockPart` with its index, its UTF-16 offset into the text, its
  messages, an error if part of it failed, whether a `json` fence wrapped it, and its source: the
  exact characters taken out of the text for it, so putting every source back at its offset gives
  the answer as written. A block opens only at a tag that begins a line, outside Markdown code
  fences and code spans, including a fence that opens a list item and a code span across lines; a
  `json` fence around a block belongs to the block. A line feed, a carriage return or both end a
  line. Text the stream holds back while it decides is bounded, and `MaxAnswerLength` (4,000,000
  characters by default) bounds the answer it reads. Off by default.
- A block skipped for being too long, or for an error inside its JSON, is now followed through
  its strings to its own close tag, so a close tag inside a string no longer leaves the rest of its
  JSON in the text. A block that starts with a backtick but no Markdown fence line is an error that
  ends at its own close tag instead of swallowing the text after it.
- `A2UIPromptBuilder` writes a catalog's instructions once, after the schema section, instead of
  also inside the catalog's schema. A prompt over the basic catalog is about 3,400 characters
  shorter; the catalog and its document are unchanged. A catalog with no instructions of its own
  keeps its document's instructions in the schema.

### BlazorA2UI.Agent.AspNetCore

- `A2UIAgentTurn.SendModelResponseAsync` sends a lossless block's messages once the block closes,
  and returns a failed block's error without sending any of it.

## 1.0.0 (2026-12-12)

The first stable release. It follows A2UI v1.0 and its basic catalog as the specification stands
today, and from here on the public API changes only as semantic versioning allows. It has two
breaking changes since 1.0.0-preview.1, both from the specification. Update with
`dotnet add package BlazorA2UI` (and the same for the other three packages).

### BlazorA2UI.Core

Follows the A2UI v1.0 specification and conformance suites as of a2ui-project/a2ui commit
`0ceb6de`.

- **Breaking:** a function name in an expression (`${name(...)}`) must be a UAX #31 identifier:
  an XID_Start code point or `_`, then XID_Continue code points. A name with `/`, `.` or `-`, or
  one that starts with a digit, is now a parse error, and so is an argument name that is empty or
  does not start with XID_Start or `_`. Names starting with `@` are unchanged.
- **Breaking:** only a function's `value` argument takes a number written as a string. Other
  numeric arguments, such as `decimals` of `formatNumber` and `formatCurrency`, must be numbers.
- A string such as `"Infinity"` or `"NaN"` no longer counts as a number. A number `TextField`
  bound to the data model writes strings, so with one of these `numeric` now fails, `formatNumber`
  and `formatCurrency` return an empty string, and `pluralize` picks `other`.
- `pluralize` picks `other` when the count is missing, empty or not a number, instead of `zero`.
- The basic catalog's `length` accepts an array as well as a string, and counts its items.

### BlazorA2UI

- **Security:** depends on `Microsoft.AspNetCore.Components.Web` 10.0.16 instead of 10.0.0, which
  brought `Microsoft.Extensions.Validation` 10.0.0 with a high severity advisory
  ([GHSA-rqwp-67g9-2w53](https://github.com/advisories/GHSA-rqwp-67g9-2w53)).

## 1.0.0-preview.1 (2026-11-30)

The first 1.0 preview. The packages now cover the whole of A2UI v1.0 and its basic catalog on
both sides of the protocol, so the version moves to 1.0. The API is the one 1.0.0 is meant to
ship; a change before 1.0.0 is final is listed here, and a breaking one says so.

- No API or behavior changes since 0.1.0-preview.1. Update with
  `dotnet add package BlazorA2UI --version 1.0.0-preview.1` (and the same for the other three
  packages).

## 0.1.0-preview.1 (2026-11-29)

The first release, for .NET 10. It implements [A2UI](https://a2ui.org) v1.0 and its basic
catalog, on both sides of the protocol.

### BlazorA2UI.Core

- **The protocol engine, with no UI dependency:** messages, the data model and JSON Pointers,
  bindings (`{"@path"}`) and calls (`{"@call"}`), expressions, catalogs and validation.
  `MessageProcessor` takes JSON Lines, arrays or single objects as they stream in.
- **Passes the A2UI conformance suites** (`conformance/core`): expressions, functions, data model,
  data context, reserved keys, validation, `@index`, the message processor and validator,
  composition, error responses, multiple catalogs, `addCatalog` and agent function routing.
- **The basic catalog's 18 components and 14 functions.** A function the catalog does not
  implement goes to the agent with `callAgentFunction`; the agent can call the renderer's own
  functions with `callRendererFunction`.
- **Malformed input never throws** out of `Process` or `ProcessLine`. It becomes an A2UI error
  report with the spec's code, the surface id and the path, and a rejected message changes
  nothing.
- **Every message is bounded:** nesting depth, component counts, tree depth, list indices,
  pending agent calls and call timeouts. Regular expressions from a message use the A2UI regex
  dialect, with no backreferences or lookaround, checks for nested quantifiers, length limits and
  a match timeout. `openUrl` accepts only `http` and `https`, and only from a user action.
- **Trimmable,** so a Blazor WebAssembly app can publish with trimming.

### BlazorA2UI

- **The basic catalog as Razor components,** registered with `AddA2UI` and drawn by
  `A2UISurface`. A custom catalog maps its components to your own Razor components, and any
  component can be turned off.
- **Opening an answer never makes the browser fetch anything.** `Image`, `Video` and
  `AudioPlayer` load only through the media allowlist the host registers; without one they render
  a blocked placeholder.
- **No model value reaches an inline style, raw HTML or JavaScript.** Layout options are
  enumerations mapped to the classes in `a2ui.css`. The only script is `a2ui.js`, the focus
  helpers of `Modal`.
- **`A2UIAgentClient`** connects a surface to an agent endpoint over `HttpClient`, as JSON Lines
  or server-sent events, and sends the user's actions back.
- **Works in Blazor Server, WebAssembly and .NET MAUI Blazor Hybrid,** and is trimmable.

### BlazorA2UI.Agent

- **Typed builders for the basic catalog's components and for messages,** and a JSON Lines
  writer. A nested component tree is flattened into the wire format.
- **A validator that checks messages the way a renderer would,** before they are sent.
- **`A2UIPromptBuilder`** writes the part of a system prompt that teaches a model to answer
  with A2UI, and `A2UIResponseParser` and `A2UIResponseStream` read the answer back into text
  and messages, in the format of Google's Python agent SDK.
- **`A2UIRendererMessageProcessor`** checks and routes what the renderer sends back: actions,
  agent function calls, answers to renderer function calls and errors.
- The package depends on nothing but `BlazorA2UI.Core`.

### BlazorA2UI.Agent.AspNetCore

- **`MapA2UIAgent`** maps one `POST` endpoint that runs the agent's turns and streams its
  messages as JSON Lines or server-sent events, checking each one before it is sent.
- **Conversations** keep their surfaces and pending renderer calls between requests, expire
  when idle, and belong to the user who started them.
- **Every request is bounded** in size and message count, and an exception in a turn never
  reaches the client.
- The package adds only the ASP.NET Core shared framework.

### All four

- **Source Link and symbol packages:** the debugger steps into the sources of the commit that
  built a package, and its symbols are on nuget.org.
- Samples: an [agent](samples/SampleAgent) on the endpoint, and
  [Blazor Server](samples/BlazorServerSample), [WebAssembly](samples/BlazorWasmSample) and
  [.NET MAUI](samples/MauiSample) apps that render it.
