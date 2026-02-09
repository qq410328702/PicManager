using System.Data.Common;
using ImageManager.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests;

/// <summary>
/// IDbContextFactory for tests that shares a single SQLite in-memory connection
/// and a single AppDbContext instance. All contexts created by this factory
/// return the same shared instance so that change tracking is consistent
/// across repository operations and test assertions.
/// Dispose the factory to close the connection.
/// </summary>
public class TestDbContextFactory : IDbContextFactory<AppDbContext>, IDisposable
{
    private readonly DbConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly NonDisposableDbContext _sharedContext;

    public TestDbContextFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        // Ensure schema is created
        using var context = new AppDbContext(_options);
        context.Database.EnsureCreated();

        // Create the shared context instance used by all callers
        _sharedContext = new NonDisposableDbContext(_options);
    }

    public AppDbContext CreateDbContext()
    {
        return _sharedContext;
    }

    /// <summary>
    /// Creates a context for direct data seeding/verification in tests.
    /// Returns the same shared context instance.
    /// </summary>
    public AppDbContext CreateContextForSeeding()
    {
        return _sharedContext;
    }

    public void Dispose()
    {
        _sharedContext.ForceDispose();
        _connection.Close();
        _connection.Dispose();
    }
}

/// <summary>
/// A DbContext subclass that suppresses Dispose/DisposeAsync calls so that
/// repository code using "await using var context = ..." does not close
/// the shared context. Call ForceDispose() to actually dispose.
/// </summary>
internal class NonDisposableDbContext : AppDbContext
{
    public NonDisposableDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public override void Dispose()
    {
        // No-op: prevent repository "await using" from disposing the shared context
    }

    public override ValueTask DisposeAsync()
    {
        // No-op: prevent repository "await using" from disposing the shared context
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Actually dispose the context. Called by TestDbContextFactory.Dispose().
    /// </summary>
    public void ForceDispose()
    {
        base.Dispose();
    }
}
