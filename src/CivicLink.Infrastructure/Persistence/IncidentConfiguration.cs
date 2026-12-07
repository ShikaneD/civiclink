using System.Text.Json;
using CivicLink.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

namespace CivicLink.Infrastructure.Persistence;

public sealed class IncidentConfiguration : IEntityTypeConfiguration<Incident>
{
    private static readonly ValueComparer<HashSet<Guid>> GuidSetComparer = new(
        (a, b) => a != null && b != null && a.SetEquals(b),
        v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x.GetHashCode())),
        v => new HashSet<Guid>(v));

    public void Configure(EntityTypeBuilder<Incident> b)
    {
        b.ToTable("Incidents");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
	
        b.Property(i => i.MunicipalityId);
        b.Property(i => i.WardId);
        b.Property(i => i.Latitude);
        b.Property(i => i.Longitude);
        b.Property(i => i.ReporterId);
        b.Property(i => i.CreatedUtc);

        b.Property(i => i.Category).HasConversion<string>().HasMaxLength(32);
        b.Property(i => i.Status).HasConversion<string>().HasMaxLength(32);

        // Derived from Latitude/Longitude in CivicLinkDbContext.SetLocations. Spatial index is created in a migration.
        b.Property<Point>("Location").HasColumnType("geography").IsRequired();

        // Optimistic concurrency for state-changing operations.
        b.Property<byte[]>("RowVersion").IsRowVersion();

        // Distinct-user sets stored as JSON. Trade-off: not queryable per user; the domain enforces uniqueness.
        b.Property<HashSet<Guid>>("_verifiers").HasColumnName("Verifiers")
            .HasConversion(v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                           s => JsonSerializer.Deserialize<HashSet<Guid>>(s, (JsonSerializerOptions?)null) ?? new HashSet<Guid>(),
                           GuidSetComparer);
        b.Property<HashSet<Guid>>("_resolutionConfirmers").HasColumnName("ResolutionConfirmers")
            .HasConversion(v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                           s => JsonSerializer.Deserialize<HashSet<Guid>>(s, (JsonSerializerOptions?)null) ?? new HashSet<Guid>(),
                           GuidSetComparer);

        b.HasIndex(i => new { i.MunicipalityId, i.Status });
        b.HasIndex(i => i.ReporterId);
        b.HasIndex(i => i.MergedIntoId);

        b.OwnsMany(i => i.Reports, r =>
        {
            r.ToTable("IncidentReports");
            r.WithOwner().HasForeignKey("IncidentId");
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).ValueGeneratedNever();
            r.Property(x => x.Description).HasMaxLength(2000);
            r.HasIndex("IncidentId");
        });
        b.Navigation(i => i.Reports).HasField("_reports").UsePropertyAccessMode(PropertyAccessMode.Field);

        b.OwnsMany(i => i.References, r =>
        {
            r.ToTable("IncidentOfficialReferences");
            r.WithOwner().HasForeignKey("IncidentId");
            r.Property<int>("Id").ValueGeneratedOnAdd();
            r.HasKey("Id");
            r.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
            r.Property(x => x.Source).HasConversion<string>().HasMaxLength(32);
            r.Property(x => x.Number).HasMaxLength(64);
            r.HasIndex("IncidentId", nameof(OfficialReference.Channel), nameof(OfficialReference.Number)).IsUnique();
        });
        b.Navigation(i => i.References).HasField("_references").UsePropertyAccessMode(PropertyAccessMode.Field);

        b.OwnsMany(i => i.History, h =>
        {
            h.ToTable("IncidentStatusHistory");
            h.WithOwner().HasForeignKey("IncidentId");
            h.Property<int>("Id").ValueGeneratedOnAdd();
            h.HasKey("Id");
            h.Property(x => x.From).HasConversion<string>().HasMaxLength(32);
            h.Property(x => x.To).HasConversion<string>().HasMaxLength(32);
            h.Property(x => x.ActorRole).HasConversion<string>().HasMaxLength(32);
            h.Property(x => x.Note).HasMaxLength(1000);
            h.HasIndex("IncidentId");
        });
        b.Navigation(i => i.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
