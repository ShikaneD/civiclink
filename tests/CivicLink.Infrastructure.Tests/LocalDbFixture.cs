using CivicLink.Infrastructure;
using CivicLink.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CivicLink.Infrastructure.Tests;

/// <summary>Creates a throwaway LocalDB database by applying the real migrations, and deletes it afterwards.</summary>
public sealed class LocalDbFixture : IDisposable
{
    public string ConnectionString { get; }

    public LocalDbFixture()
    {
        ConnectionString = DbDefaults.LocalDb($"CivicLink_Test_{Guid.NewGuid():N}");
        using var db = CreateContext();
        db.Database.Migrate();
    }

    public CivicLinkDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CivicLinkDbContext>()
            .UseSqlServer(ConnectionString, o => o.UseNetTopologySuite())
            .Options);

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        using var db = CreateContext();
        db.Database.EnsureDeleted();
    }
}
