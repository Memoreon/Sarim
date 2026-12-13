using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Sarim.Core;
using Sarim.Core.Enforcement;
using Sarim.Core.Http;
using Sarim.Core.Ipc;
using Sarim.Core.Time;
using Sarim.Service.Enforcement;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Sarim.Service.Http;

/// <summary>
/// Loopback HTTP API for the browser extension. Every /api request must carry the shared token (compared in
/// constant time), a loopback Host header (defeats DNS rebinding) and, when the browser sends an Origin, the
/// Sarim extension's own origin (a web page can never talk to the API, even if it learned the token).
/// POST /api/heartbeat goes further: the Origin is mandatory and the body is validated against a strict schema,
/// because an accepted heartbeat is what keeps a browser alive past the watchdog.
/// </summary>
public static partial class ExtensionApiEndpoints
{
    public const int MaxRequestBodyBytes = 16 * 1024;
    public const int MaxInstanceIdLength = 64;
    private static readonly string ExtensionOrigin = $"chrome-extension://{SarimConstants.ExtensionId}";

    /// <summary>The only browser names a heartbeat may carry: exactly those the watchdog enforces (bounds the tracker).</summary>
    private static readonly HashSet<string> AllowedBrowsers =
        new(BrowserWatchdog.WatchedExecutables.Values, StringComparer.Ordinal);

    /// <summary>Kestrel limits for the extension API: tiny bodies and headers, bounded connections, short timeouts.</summary>
    public static void ApplyHardenedLimits(KestrelServerOptions kestrel)
    {
        kestrel.AddServerHeader = false;
        var limits = kestrel.Limits;
        limits.MaxRequestBodySize = MaxRequestBodyBytes;
        limits.MaxRequestHeadersTotalSize = 16 * 1024;
        limits.MaxRequestHeaderCount = 40;
        limits.MaxRequestLineSize = 4 * 1024;
        limits.MaxConcurrentConnections = 64;
        limits.MaxConcurrentUpgradedConnections = 0;
        limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
    }

    public static IServiceCollection AddSarimJson(this IServiceCollection services) =>
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });

    public static IEndpointRouteBuilder MapExtensionApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            if (!IsLoopbackHost(http.Request.Host.Host) || !IsAllowedOrigin(http.Request.Headers.Origin.ToString()))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var expected = http.RequestServices.GetRequiredService<AuthTokenStore>().Token;
            var provided = http.Request.Headers[SarimConstants.AuthHeaderName].ToString();
            if (!AuthToken.Matches(expected, provided))
                return Results.Unauthorized();

            return await next(context);
        });

        api.MapGet("/rules", (IEnforcementSnapshotProvider snapshots, ISystemClock clock) =>
        {
            var snapshot = snapshots.Current;
            var rules = snapshot.Rules;
            return Results.Ok(new ExtensionRulesResponse(
                rules.WebBlockActive,
                rules.Domains,
                rules.UrlPatterns,
                rules.UrlKeywords,
                rules.TitleKeywords,
                snapshot.Locks.Where(l => l.IsEnforcing).Select(LockSummary.From).ToList(),
                clock.UtcNow));
        });

        api.MapPost("/heartbeat", (HttpRequest request, HeartbeatRequest body, HeartbeatTracker tracker, ISystemClock clock) =>
        {
            // The group filter lets an absent Origin through for GETs; a heartbeat must prove it is the extension.
            var origin = request.Headers.Origin.ToString();
            if (origin.Length == 0 || !IsAllowedOrigin(origin))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var browser = body.Browser?.Trim().ToLowerInvariant() ?? "";
            if (!AllowedBrowsers.Contains(browser) ||
                body.ExtensionVersion is null || !ExtensionVersionRegex().IsMatch(body.ExtensionVersion) ||
                (body.InstanceId is not null && !InstanceIdRegex().IsMatch(body.InstanceId)))
                return Results.BadRequest();

            // Without incognito access the extension cannot see private windows, so a heartbeat from it does
            // not prove the browser is covered. Not recording it lets the watchdog close that browser.
            if (!body.IncognitoAllowed)
                return Results.Ok(new HeartbeatResponse(false, clock.UtcNow, Rejection: HeartbeatRejection.IncognitoAccessRequired));

            tracker.Record(browser);
            return Results.Ok(new HeartbeatResponse(true, clock.UtcNow));
        });

        return app;
    }

    /// <summary>No Origin (service worker GETs, tests) or exactly the extension's origin.</summary>
    private static bool IsAllowedOrigin(string origin) =>
        origin.Length == 0 || string.Equals(origin, ExtensionOrigin, StringComparison.OrdinalIgnoreCase);

    private static bool IsLoopbackHost(string host) =>
        host is "127.0.0.1" or "localhost" or "[::1]" or "::1";

    // \z, not $: $ also matches before a trailing newline.
    [GeneratedRegex(@"^[0-9.]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionVersionRegex();

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIdRegex();
}
