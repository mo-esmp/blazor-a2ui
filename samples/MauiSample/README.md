# .NET MAUI Blazor Hybrid sample

A .NET MAUI app that renders A2UI surfaces in a `BlazorWebView` and talks to the
[sample agent](../SampleAgent/README.md) through `A2UIAgentClient`. Its Chat page is the one the
[WebAssembly sample](../BlazorWasmSample/README.md) has. Its Checks page holds the parts of the
components that depend on the web view, so they can be tried on each platform without an agent.

What a hybrid app changes:

- **HttpClient.** MAUI registers no `HttpClient`, so the app passes one to `AddA2UIAgentClient`.
  It is a native client, not the web view's fetch, so the agent needs no CORS entry for the app.
- **Agent address.** The Android emulator reaches the computer's `localhost` at `10.0.2.2`, so the
  app calls `http://10.0.2.2:5080/a2ui` there and `http://localhost:5080/a2ui` everywhere else.
  Android allows plain http only to `10.0.2.2` (`Platforms/Android/Resources/xml/network_security_config.xml`),
  and iOS and Mac Catalyst only to local addresses (`NSAllowsLocalNetworking` in `Info.plist`).
- **Stylesheet.** `wwwroot/index.html` links `_content/BlazorA2UI/a2ui.css`, as a WebAssembly app
  does. `BlazorWebView` serves the package's static web assets from that path.
- **Media.** `BlazorWebView` serves the app's own files from `https://0.0.0.1/` on Windows and
  Android, and from `app://0.0.0.1/` on iOS and Mac Catalyst. The media allowlist takes only http
  and https prefixes, so the app's own `media/` folder is allowed on Windows and Android only. On
  iOS and Mac Catalyst both images on the Checks page are blocked.
- **Links.** `openUrl` goes through `MauiUrlLauncher`, which opens the system browser with
  `Launcher.Default`. The web view never navigates to a model's URL.
- **Time zone.** `getTimeZone` answers with the device's time zone.

## Run it

Install the MAUI workload once (`dotnet workload install maui`), then start the agent and the app
in two terminals. On Windows:

```bash
dotnet run --project samples/SampleAgent
dotnet build samples/MauiSample -t:Run -f net10.0-windows10.0.19041.0
```

On a Mac use `-f net10.0-maccatalyst` or `-f net10.0-ios`, and with an Android emulator running
use `-f net10.0-android`. The agent runs offline without an API key; see its README to use a
model. The project is not in `BlazorA2UI.sln`, because the Linux CI runner has no MAUI workload;
CI builds it for Windows in a separate job.

## Pages

- **Chat** (`/`) sends your text to the agent and shows its answers. Type "Book a table" to get
  the booking form. Book makes the agent call the renderer function `getTimeZone`.
- **Checks** (`/checks`) renders a local surface:
  - A `Modal`. Opening it moves focus into the dialog, Tab and Shift+Tab wrap between its first
    and last controls, Escape closes it, and focus goes back to the button that opened it.
  - Three `DateTimeInput`s (date, time, and both), which open the platform's pickers. The line
    under them shows the values they wrote to the data model.
  - Two `Image`s: one from the app's `media/` folder, which loads on Windows and Android, and one
    from a host the allowlist does not name, which is always a blocked placeholder.
