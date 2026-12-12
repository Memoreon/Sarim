using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FocusGuard.Core;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Http;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Time;
using FocusGuard.Service.Enforcement;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace FocusGuard.Service.Http;

/// <summary>
/// Loopback HTTP API for the browser extension. Every /api request must carry the shared token (compared in
/// constant time), a loopback Host header (defeats DNS rebinding) and, when the browser sends an Origin, the
/// FocusGuard extension's own origin (a web page can never talk to the API, even if it learned the token).
/// </summary>
public static partial class ExtensionApiEndpoints
{
    public const int MaxRequestBodyBytes = 16 * 1024;
    public const int MaxInstanceIdLength = 64;
    private static readonly string ExtensionOrigin = $"chrome-extension://{FocusGuardConstants.ExtensionId}";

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

    public static IServiceCollection AddFocusGuardJson(this IServiceCollection services) =>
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
            var provided = http.Request.Headers[FocusGuardConstants.AuthHeaderName].ToString();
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

        api.MapPost("/heartbeat", (HeartbeatRequest body, HeartbeatTracker tracker, ISystemClock clock) =>
        {
            var browser = body.Browser?.Trim().ToLowerInvariant() ?? "";
            if (!BrowserNameRegex().IsMatch(browser) || (body.ExtensionVersion?.Length ?? 0) > 32 ||
                (body.InstanceId?.Length ?? 0) > MaxInstanceIdLength)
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

    [GeneratedRegex("^[a-z]{2,20}$")]
    private static partial Regex BrowserNameRegex();
}
