using BlazorA2UI.BlazorServerSample;
using BlazorA2UI.Evaluation;
using BlazorA2UI.Functions;
using BlazorA2UI.Media;
using BlazorA2UI.SampleAgent;

namespace BlazorA2UI.MauiSample;

/// <summary>
/// Registers the renderer: the A2UI services with the sample catalog, the media allowlist and a URL launcher, and the
/// client that connects them to the agent.
/// </summary>
internal static class SampleRenderer
{
    /// <summary>
    /// The client that sends to the agent. The app has one web view, so one client lasts as long as the app. It is a
    /// native client, not the browser's, so the agent needs no CORS entry for the app.
    /// </summary>
    private static readonly HttpClient s_http = new();

    /// <summary>
    /// Adds the renderer's services: a processor with the basic and sample catalogs, the media allowlist, a launcher
    /// that opens links in the system browser, the chat's transcript, and an agent client that streams server-sent
    /// events, so the agent's text arrives too.
    /// </summary>
    /// <returns>The services, for chaining.</returns>
    /// <param name="services">The services.</param>
    /// <param name="options">The sample's settings.</param>
    public static IServiceCollection AddSampleRenderer(this IServiceCollection services, SampleRendererOptions options)
    {
        services.AddA2UI(a2ui =>
        {
            foreach (string prefix in options.MediaPrefixes)
            {
                a2ui.Media.Allow(prefix, A2UIMediaKind.Image);
            }

            a2ui.Catalogs.Add(SampleCatalog.Create().WithFunctions(new Dictionary<string, A2UIFunction>
            {
                [SampleCatalog.GetTimeZone] = GetTimeZoneAsync,
            }));
        });
        services.AddScoped<IA2UIUrlLauncher, MauiUrlLauncher>();
        services.AddScoped<ChatTranscript>();
        services.AddA2UIAgentClient(
            client =>
            {
                client.Endpoint = options.AgentEndpoint;
                client.Format = A2UIAgentStreamFormat.EventStream;
            },
            _ => s_http);
        return services;
    }

    /// <summary>
    /// Implements the sample catalog's <c>getTimeZone</c>: the agent calls it while it books a table. The app runs on
    /// the device, so the local time zone is the device's.
    /// </summary>
    /// <returns>The device's IANA time zone, or null when it has none; the agent then uses UTC.</returns>
    /// <param name="invocation">The call, which has no arguments.</param>
    private static ValueTask<JsonNode?> GetTimeZoneAsync(FunctionInvocation invocation) =>
        ValueTask.FromResult<JsonNode?>(IanaId(TimeZoneInfo.Local));

    /// <summary>
    /// Gets a time zone's IANA id, converting a Windows id when the app runs on Windows.
    /// </summary>
    /// <returns>The IANA id, or null when the zone has none, such as a custom zone.</returns>
    /// <param name="zone">The time zone.</param>
    private static string? IanaId(TimeZoneInfo zone)
    {
        if (zone.HasIanaId)
        {
            return zone.Id;
        }

        return TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out string? ianaId) ? ianaId : null;
    }
}
