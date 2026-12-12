using FocusGuard.Core.Http;
using FocusGuard.Core.Tests.TestDoubles;

namespace FocusGuard.Core.Tests.Enforcement;

public sealed class ExtensionPolicyPublisherTests
{
    private readonly FakeRegistryStore _registry = new();

    [Fact]
    public void Extension_id_is_a_valid_chromium_id()
    {
        Assert.Matches("^[a-p]{32}$", FocusGuardConstants.ExtensionId);
    }

    [Theory]
    [InlineData(@"SOFTWARE\Policies\Google\Chrome")]
    [InlineData(@"SOFTWARE\Policies\Microsoft\Edge")]
    [InlineData(@"SOFTWARE\Policies\BraveSoftware\Brave")]
    public void Publishes_token_as_managed_storage_policy_for_each_browser(string browserRoot)
    {
        new ExtensionPolicyPublisher(_registry).Publish("token-123");

        var key = $@"{browserRoot}\3rdparty\extensions\{FocusGuardConstants.ExtensionId}\policy";
        Assert.Equal("token-123", _registry.GetValue(key, ExtensionPolicyPublisher.TokenValueName));
    }

    [Fact]
    public void Lists_one_policy_key_per_supported_browser()
    {
        Assert.Equal(3, ExtensionPolicyPublisher.PolicyKeys.Count);
        Assert.All(ExtensionPolicyPublisher.PolicyKeys, k => Assert.EndsWith(@"\policy", k));
    }

    [Fact]
    public void Republishing_overwrites_a_stale_token()
    {
        var publisher = new ExtensionPolicyPublisher(_registry);
        publisher.Publish("old");
        publisher.Publish("new");

        Assert.All(ExtensionPolicyPublisher.PolicyKeys,
            k => Assert.Equal("new", _registry.GetValue(k, ExtensionPolicyPublisher.TokenValueName)));
    }
}
