using Sarim.Core.Data;
using Microsoft.Data.Sqlite;

namespace Sarim.Core.Tests.Data;

/// <summary>Gives each test a fresh on-disk SQLite database (WAL mode needs a real file).</summary>
public abstract class DatabaseTestBase : IAsyncLifetime
{
    protected string TempDirectory { get; } =
        Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));

    protected SarimDatabase Db { get; private set; } = null!;

    public virtual async Task InitializeAsync()
    {
        Db = new SarimDatabase(Path.Combine(TempDirectory, "sarim.db"));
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
