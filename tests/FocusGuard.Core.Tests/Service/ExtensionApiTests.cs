using System.Net;
using System.Net.Http.Json;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Http;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Tests.TestDoubles;
using FocusGuard.Core.Time;
using FocusGuard.Service.Enforcement;
using FocusGuard.Service.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace FocusGuard.Core.Tests.Service;

/// <summary>Spins up the real Kestrel endpoint on a random loopback port.</summary>
public sealed class ExtensionApiTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly FakeClock _tokenClock = new();
    private readonly FakeSnapshotProvider _snapshot = new();
    private HeartbeatTracker _tracker = null!;
    private AuthTokenStore _token = null!;
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        _tracker = new HeartbeatTracker(_clock);
        _token = new AuthTokenStore(Path.Combine(_dir, "auth.token"), () => _tokenClock.UptimeMs);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(k =>
        {
            ExtensionApiEndpoints.ApplyHardenedLimits(k);
            k.Listen(IPAddress.Loopback, 0);
        });
        builder.Services.AddFocusGuardJson();
        builder.Services.AddSingleton<IEnforcementSnapshotProvider>(_snapshot);
        builder.Services.AddSingleton(_tracker);
        builder.Services.AddSingleton(_token);
        builder.Services.AddSingleton<ISystemClock>(_clock);

        _app = builder.Build();
        _app.MapExtensionApi();
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        Directory.Delete(_dir, recursive: true);
    }

    private HttpRequestMessage Authed(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add(FocusGuardConstants.AuthHeaderName, _token.Token);
        return request;
    }

    [Fact]
    public async Task Missing_token_is_unauthorized()
    {
        var response = await _http.GetAsync(ExtensionApiRoutes.Rules);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_token_is_unauthorized()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ExtensionApiRoutes.Rules);
        request.Headers.Add(FocusGuardConstants.AuthHeaderName, "not-the-token");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Foreign_host_header_is_forbidden_to_block_dns_rebinding()
    {
        var request = Authed(HttpMethod.Get, ExtensionApiRoutes.Rules);
        request.Headers.Host = "evil.example";

        Assert.Equal(HttpStatusCode.Forbidden, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Rules_returns_active_rules_and_enforcing_locks()
    {
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(10), 1, _clock) with { Id = 3 };
        _snapshot.Current = new EnforcementSnapshot(
            ActiveRuleSet.Empty with { Domains = ["reddit.com"], UrlPatterns = ["youtube.com/shorts/*"] },
            [new LockEvaluation(lck, true, TimeSpan.FromMinutes(10))],
            _clock.UtcNow);

        var response = await _http.SendAsync(Authed(HttpMethod.Get, ExtensionApiRoutes.Rules));
        var body = await response.Content.ReadFromJsonAsync<ExtensionRulesResponse>(IpcJson.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.True(body.WebBlockActive);
        Assert.Equal(new[] { "reddit.com" }, body.Domains);
        Assert.Equal(new[] { "youtube.com/shorts/*" }, body.UrlPatterns);
        Assert.Equal(3, Assert.Single(body.ActiveLocks).Id);
    }

    [Fact]
    public async Task Heartbeat_is_recorded()
    {
        var request = Authed(HttpMethod.Post, ExtensionApiRoutes.Heartbeat);
        request.Content = JsonContent.Create(new HeartbeatRequest("chrome", "1.0.0", IncognitoAllowed: true), options: IpcJson.Options);

        var response = await _http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(_tracker.IsAlive("chrome"));
    }

    [Fact]
    public async Task Heartbeat_without_incognito_access_does_not_count()
    {
        // Without incognito access the extension cannot see Incognito windows, so its heartbeat
        // does not prove the browser is covered; the watchdog must still treat it as missing.
        var request = Authed(HttpMethod.Post, ExtensionApiRoutes.Heartbeat);
        request.Content = JsonContent.Create(new HeartbeatRequest("chrome", "1.0.0", IncognitoAllowed: false), options: IpcJson.Options);

        var response = await _http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HeartbeatResponse>(IpcJson.Options);
        Assert.False(body!.Accepted);
        Assert.Equal(HeartbeatRejection.IncognitoAccessRequired, body.Rejection);
        Assert.False(_tracker.IsAlive("chrome"));
    }

    [Fact]
    public async Task Rules_response_tells_the_extension_the_heartbeat_timeout()
    {
        var response = await _http.SendAsync(Authed(HttpMethod.Get, ExtensionApiRoutes.Rules));
        var body = await response.Content.ReadFromJsonAsync<ExtensionRulesResponse>(IpcJson.Options);

        Assert.Equal(FocusGuardConstants.ExtensionHeartbeatTimeoutMs, body!.HeartbeatTimeoutMs);
    }

    [Fact]
    public async Task Heartbeat_with_invalid_browser_name_is_rejected()
    {
        var request = Authed(HttpMethod.Post, ExtensionApiRoutes.Heartbeat);
        request.Content = JsonContent.Create(new HeartbeatRequest("chrome\r\nx", "1.0.0", false), options: IpcJson.Options);

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Request_from_a_web_page_origin_is_forbidden_even_with_the_token()
    {
        var request = Authed(HttpMethod.Get, ExtensionApiRoutes.Rules);
        request.Headers.Add("Origin", "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Request_from_the_extension_origin_is_allowed()
    {
        var request = Authed(HttpMethod.Get, ExtensionApiRoutes.Rules);
        request.Headers.Add("Origin", $"chrome-extension://{FocusGuardConstants.ExtensionId}");

        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Request_from_another_extension_is_forbidden()
    {
        var request = Authed(HttpMethod.Get, ExtensionApiRoutes.Rules);
        request.Headers.Add("Origin", "chrome-extension://abcdefghijklmnopabcdefghijklmnop");

        Assert.Equal(HttpStatusCode.Forbidden, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Heartbeat_with_oversized_instance_id_is_rejected()
    {
        var request = Authed(HttpMethod.Post, ExtensionApiRoutes.Heartbeat);
        request.Content = JsonContent.Create(new HeartbeatRequest("chrome", "1.0.0", true, new string('i', 200)), options: IpcJson.Options);

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Oversized_request_body_is_refused()
    {
        var request = Authed(HttpMethod.Post, ExtensionApiRoutes.Heartbeat);
        request.Content = new StringContent("{\"browser\":\"" + new string('a', 40_000) + "\"}", System.Text.Encoding.UTF8, "application/json");

        var response = await _http.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Token_rotated_on_disk_is_accepted_and_old_token_refused()
    {
        var path = _token.Path;
        var old = _token.Token;
        var rotated = AuthToken.Generate();
        File.WriteAllText(path, rotated);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        _tokenClock.Advance(TimeSpan.FromSeconds(10));

        var withNew = new HttpRequestMessage(HttpMethod.Get, ExtensionApiRoutes.Rules);
        withNew.Headers.Add(FocusGuardConstants.AuthHeaderName, rotated);
        var withOld = new HttpRequestMessage(HttpMethod.Get, ExtensionApiRoutes.Rules);
        withOld.Headers.Add(FocusGuardConstants.AuthHeaderName, old);

        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(withNew)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(withOld)).StatusCode);
    }

    private sealed class FakeSnapshotProvider : IEnforcementSnapshotProvider
    {
        public EnforcementSnapshot Current { get; set; } = EnforcementSnapshot.Empty;
    }
}
