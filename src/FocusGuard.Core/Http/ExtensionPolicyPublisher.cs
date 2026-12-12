using FocusGuard.Core.Enforcement;

namespace FocusGuard.Core.Http;

/// <summary>
/// Hands the shared auth token to the browser extension through Chromium's "3rdparty" extension policy.
/// The browser exposes these values to the extension as <c>chrome.storage.managed</c>, so the extension
/// never needs file-system access to <c>auth.token</c>.
/// </summary>
public sealed class ExtensionPolicyPublisher(IRegistryStore registry)
{
    public const string TokenValueName = "authToken";

    private static readonly string[] BrowserPolicyRoots =
    [
        @"SOFTWARE\Policies\Google\Chrome",
        @"SOFTWARE\Policies\Microsoft\Edge",
        @"SOFTWARE\Policies\BraveSoftware\Brave",
    ];

    public static IReadOnlyList<string> PolicyKeys { get; } = BrowserPolicyRoots
        .Select(root => $@"{root}\3rdparty\extensions\{FocusGuardConstants.ExtensionId}\policy")
        .ToList();

    public void Publish(string token)
    {
        foreach (var key in PolicyKeys)
        {
            if (registry.GetValue(key, TokenValueName) as string != token)
                registry.SetValue(key, TokenValueName, token);
        }
    }
}
