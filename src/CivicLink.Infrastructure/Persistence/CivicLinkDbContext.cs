using CivicLink.Domain;
using CivicLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace CivicLink.Infrastructure.Persistence;

public sealed class CivicLinkDbContext(DbContextOptions<CivicLinkDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options)
{
    public const int Wgs84 = 4326;

    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CivicLinkDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetLocations();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        SetLocations();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>The domain stores plain latitude/longitude; the geography column is derived on insert (coordinates are immutable).</summary>
    private void SetLocations()
    {
        foreach (var entry in ChangeTracker.Entries<Incident>().Where(e => e.State == EntityState.Added))
        {
            entry.Property("Location").CurrentValue =
                new Point(entry.Entity.Longitude, entry.Entity.Latitude) { SRID = Wgs84 };
        }
    }
}
