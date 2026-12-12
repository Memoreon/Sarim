using FocusGuard.Service.Http;

namespace FocusGuard.Core.Tests.Service;

public sealed class AuthTokenStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));
    private string TokenPath => Path.Combine(_dir, "auth.token");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Creates_token_file_when_missing()
    {
        var store = new AuthTokenStore(TokenPath);

        Assert.True(store.Token.Length >= 43);
        Assert.Equal(store.Token, File.ReadAllText(TokenPath));
    }

    [Fact]
    public void Reuses_existing_token()
    {
        var first = new AuthTokenStore(TokenPath).Token;

        Assert.Equal(first, new AuthTokenStore(TokenPath).Token);
    }

    [Fact]
    public void Replaces_token_that_is_too_short()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(TokenPath, "abc");

        Assert.NotEqual("abc", new AuthTokenStore(TokenPath).Token);
    }
}
