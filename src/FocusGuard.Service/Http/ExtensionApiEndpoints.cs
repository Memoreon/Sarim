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

namespace FocusGuard.Service.Http;

/// <summary>
/// Loopback HTTP API for the browser extension. Every /api request must carry the shared token and a
/// loopback Host header (the latter defeats DNS-rebinding attacks from web pages).
/// </summary>
public static partial class ExtensionApiEndpoints
{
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
            if (!IsLoopbackHost(http.Request.Host.Host))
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
            if (!BrowserNameRegex().IsMatch(browser) || (body.ExtensionVersion?.Length ?? 0) > 32)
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

    private static bool IsLoopbackHost(string host) =>
        host is "127.0.0.1" or "localhost" or "[::1]" or "::1";

    [GeneratedRegex("^[a-z]{2,20}$")]
    private static partial Regex BrowserNameRegex();
}
