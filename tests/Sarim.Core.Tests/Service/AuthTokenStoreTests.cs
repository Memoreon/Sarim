using System.Security.AccessControl;
using System.Security.Principal;
using Sarim.Core.Http;
using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Http;

namespace Sarim.Core.Tests.Service;

public sealed class AuthTokenStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));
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

    private readonly FakeClock _clock = new();

    private AuthTokenStore NewStore() => new(TokenPath, () => _clock.UptimeMs, readAttempts: 2, retryDelay: TimeSpan.Zero);

    private void Rotate(string content)
    {
        File.WriteAllText(TokenPath, content);
        File.SetLastWriteTimeUtc(TokenPath, DateTime.UtcNow.AddMinutes(1));
        _clock.Advance(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Token_rotated_on_disk_is_picked_up_and_reported()
    {
        var store = NewStore();
        string? reported = null;
        store.TokenChanged += t => reported = t;
        var rotated = AuthToken.Generate();

        Rotate(rotated);

        Assert.Equal(rotated, store.Token);
        Assert.Equal(rotated, reported);
    }

    [Fact]
    public void Disk_is_not_rechecked_on_every_request()
    {
        var store = NewStore();
        var original = store.Token;
        File.WriteAllText(TokenPath, AuthToken.Generate());
        File.SetLastWriteTimeUtc(TokenPath, DateTime.UtcNow.AddMinutes(1));

        Assert.Equal(original, store.Token); // refresh interval has not elapsed
    }

    [Fact]
    public void Malformed_rotation_is_ignored()
    {
        var store = NewStore();
        var original = store.Token;

        Rotate("short");

        Assert.Equal(original, store.Token);
    }

    [Fact]
    public void Deleted_token_file_is_recreated_with_the_same_token()
    {
        var store = NewStore();
        var original = store.Token;
        File.Delete(TokenPath);
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(original, store.Token);
        Assert.Equal(original, File.ReadAllText(TokenPath));
    }

    [Fact]
    public void Rewritten_token_keeps_users_read_when_hardening()
    {
        var store = new AuthTokenStore(TokenPath, () => _clock.UptimeMs, readAttempts: 2, retryDelay: TimeSpan.Zero, shouldHarden: () => true);
        AssertUsersCanReadOnly();

        File.Delete(TokenPath);
        _clock.Advance(TimeSpan.FromSeconds(10));
        _ = store.Token; // recreated by an atomic rewrite, which inherits the folder's ACL only

        AssertUsersCanReadOnly();
    }

    [Fact]
    public void Token_acl_is_left_alone_when_not_hardening()
    {
        _ = new AuthTokenStore(TokenPath, shouldHarden: () => false);

        var rules = new FileInfo(TokenPath).GetAccessControl()
            .GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier));
        Assert.Empty(rules);
    }

    private void AssertUsersCanReadOnly()
    {
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var rules = new FileInfo(TokenPath).GetAccessControl()
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().ToList();
        Assert.DoesNotContain(rules, r => r.AccessControlType == AccessControlType.Deny);
        var explicitUsers = Assert.Single(rules, r => r.IdentityReference.Equals(users) && !r.IsInherited);
        Assert.Equal(AccessControlType.Allow, explicitUsers.AccessControlType);
        Assert.Equal(FileSystemRights.Read | FileSystemRights.Synchronize, explicitUsers.FileSystemRights | FileSystemRights.Synchronize);
    }

    [Fact]
    public void Token_file_locked_at_startup_does_not_crash_and_is_adopted_once_readable()
    {
        var real = AuthToken.Generate();
        Directory.CreateDirectory(_dir);
        File.WriteAllText(TokenPath, real);

        AuthTokenStore store;
        using (new FileStream(TokenPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // e.g. antivirus scan
        {
            store = NewStore();
            Assert.False(string.IsNullOrEmpty(store.Token));
        }

        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(real, store.Token);
    }
}
