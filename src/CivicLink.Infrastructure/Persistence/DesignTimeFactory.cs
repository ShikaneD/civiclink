using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CivicLink.Infrastructure.Persistence;

/// <summary>Used by `dotnet ef`. Set CIVICLINK_DB to target another database; defaults to LocalDB CivicLink_Dev.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<CivicLinkDbContext>
{
    public CivicLinkDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("CIVICLINK_DB") ?? DbDefaults.LocalDb("CivicLink_Dev");
        var options = new DbContextOptionsBuilder<CivicLinkDbContext>()
            .UseSqlServer(cs, o => o.UseNetTopologySuite())
            .Options;
        return new CivicLinkDbContext(options);
    }
}
