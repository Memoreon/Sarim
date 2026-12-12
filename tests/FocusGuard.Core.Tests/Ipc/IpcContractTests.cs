using System.Text.Json;
using FocusGuard.Core.Http;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Tests.TestDoubles;

namespace FocusGuard.Core.Tests.Ipc;

public class IpcContractTests
{
    [Fact]
    public void Enums_serialize_as_camel_case_strings()
    {
        var json = JsonSerializer.Serialize(new AddRuleRequest(1, RuleType.UrlPattern, "x.com/y"), IpcJson.Options);

        Assert.Contains("\"type\":\"urlPattern\"", json);
    }

    [Fact]
    public void Failed_response_carries_error_code()
    {
        var id = Guid.NewGuid();
        var response = IpcResponse.Fail(id, IpcErrorCodes.LockActive, "Blocklist is locked.");

        Assert.False(response.Success);
        Assert.Equal(id, response.RequestId);
        Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
    }

    [Fact]
    public void Ok_response_payload_round_trips_through_json()
    {
        var response = IpcResponse.Ok(Guid.NewGuid(), new UnlockChallenge(4, "abc"));

        var json = JsonSerializer.Serialize(response, IpcJson.Options);
        var back = JsonSerializer.Deserialize<IpcResponse>(json, IpcJson.Options)!;

        Assert.True(back.Success);
        Assert.Equal(new UnlockChallenge(4, "abc"), back.GetPayload<UnlockChallenge>());
    }

    [Fact]
    public void Lock_summary_reports_remaining_time_in_seconds()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(2, 50, TimeSpan.FromMinutes(10), clock) with { Id = 9 };
        var eval = LockEngine.Evaluate(lck, clock, _ => null, TimeZoneInfo.Utc);

        var summary = LockSummary.From(eval);

        Assert.Equal(9, summary.Id);
        Assert.Equal(LockType.RandomText, summary.Type);
        Assert.True(summary.IsEnforcing);
        Assert.Equal(600, summary.RemainingSeconds);
        Assert.True(summary.CanUnlockWithText);
    }

    [Fact]
    public void Generated_auth_tokens_are_long_and_unique()
    {
        var a = AuthToken.Generate();
        var b = AuthToken.Generate();

        Assert.True(a.Length >= 43);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Auth_token_comparison_requires_exact_match()
    {
        var token = AuthToken.Generate();

        Assert.True(AuthToken.Matches(token, token));
        Assert.False(AuthToken.Matches(token, token.ToUpperInvariant() == token ? token + "x" : token.ToUpperInvariant()));
        Assert.False(AuthToken.Matches(token, null));
        Assert.False(AuthToken.Matches(token, ""));
    }
}
