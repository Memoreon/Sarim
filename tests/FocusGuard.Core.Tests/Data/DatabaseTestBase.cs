using FocusGuard.Core.Data;
using Microsoft.Data.Sqlite;

namespace FocusGuard.Core.Tests.Data;

/// <summary>Gives each test a fresh on-disk SQLite database (WAL mode needs a real file).</summary>
public abstract class DatabaseTestBase : IAsyncLifetime
{
    protected string TempDirectory { get; } =
        Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));

    protected FocusGuardDatabase Db { get; private set; } = null!;

    public virtual async Task InitializeAsync()
    {
        Db = new FocusGuardDatabase(Path.Combine(TempDirectory, "focusguard.db"));
        await Db.InitializeAsync();
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(TempDirectory, recursive: true); }
        catch (IOException) { /* best effort */ }
        return Task.CompletedTask;
    }
}
