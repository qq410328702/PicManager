using System.Data.Common;
using ImageManager.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests;

/// <summary>
/// IDbContextFactory for tests that shares a single SQLite in-memory connection.
/// All contexts created by this factory share the same database.
/// Dispose the factory to close the connection.
/// </summary>
public class TestDbContextFactory : IDbContextFactory<AppDbContext>, IDisposable
{
    private readonly DbConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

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
    }

    public AppDbContext CreateDbContext()
    {
        return new AppDbContext(_options);
    }

    /// <summary>
    /// Creates a context for direct data seeding/verification in tests.
    /// </summary>
    public AppDbContext CreateContextForSeeding()
    {
        return new AppDbContext(_options);
    }

    public void Dispose()
    {
        _connection.Close();
        _connection.Dispose();
    }
}
