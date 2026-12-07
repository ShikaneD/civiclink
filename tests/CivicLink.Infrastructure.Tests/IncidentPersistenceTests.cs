using CivicLink.Domain;
using CivicLink.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace CivicLink.Infrastructure.Tests;

public class IncidentPersistenceTests(LocalDbFixture fx) : IClassFixture<LocalDbFixture>
{
    private static readonly Guid Muni = Guid.NewGuid();
    private static readonly DateTime T = new(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);
    private const double Lat = -25.7479, Lon = 28.2293; // Pretoria

    private static Actor Resident() => new(Guid.NewGuid(), Role.Resident);
    private static Actor Official() => new(Guid.NewGuid(), Role.MunicipalOfficial, Muni);

    private static Incident NewIncident(Guid? muni = null, IncidentCategory c = IncidentCategory.Roads, double lat = Lat, double lon = Lon) =>
        Incident.Create(Guid.NewGuid(), Resident(), muni ?? Muni, null, c, lat, lon, "Large pothole", T);

    private async Task SaveAsync(params Incident[] incidents)
    {
        await using var db = fx.CreateContext();
        db.Incidents.AddRange(incidents);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Migrations_CreateSpatialIndexOnIncidentLocation()
    {
        await using var db = fx.CreateContext();
        var count = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE name = 'SIX_Incidents_Location' AND type_desc = 'SPATIAL'")
            .SingleAsync();
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task NewIncident_RoundTrips()
    {
        var incident = NewIncident();
        await SaveAsync(incident);

        await using var db = fx.CreateContext();
        var loaded = await db.Incidents.SingleAsync(i => i.Id == incident.Id);

        Assert.Equal(IncidentStatus.Submitted, loaded.Status);
        Assert.Equal(IncidentCategory.Roads, loaded.Category);
        Assert.Equal(Lat, loaded.Latitude);
        Assert.Equal(Lon, loaded.Longitude);
        Assert.Single(loaded.Reports);
        Assert.Single(loaded.History);
    }

    [Fact]
    public async Task ChangesToLoadedAggregate_ArePersisted()
    {
        var incident = NewIncident();
        await SaveAsync(incident);

        await using (var db = fx.CreateContext())
        {
            var loaded = await db.Incidents.SingleAsync(i => i.Id == incident.Id);
            loaded.Acknowledge(Official(), T);
            loaded.AddOfficialReference(Resident(), OfficialChannel.TshwaneApp, "SR-100200", T);
            loaded.AddReport(Resident(), "Still there", Lat, Lon, T);
            for (var n = 0; n < 3; n++) loaded.Verify(Resident());
            await db.SaveChangesAsync();
        }

        await using (var db = fx.CreateContext())
        {
            var loaded = await db.Incidents.SingleAsync(i => i.Id == incident.Id);
            Assert.Equal(IncidentStatus.Acknowledged, loaded.Status);
            Assert.True(loaded.IsOfficiallyAcknowledged);
            Assert.True(loaded.IsCommunityVerified);
            Assert.Equal(3, loaded.VerificationCount);
            Assert.Equal(2, loaded.Reports.Count);
            Assert.Single(loaded.References);
            Assert.Equal(ReferenceSource.ResidentRecorded, loaded.References[0].Source);
            Assert.Equal(2, loaded.History.Count);
        }
    }

    [Fact]
    public async Task FindDuplicateCandidates_UsesSpatialQuery_AndFiltersByCategoryAndMunicipality()
    {
        var muni = Guid.NewGuid(); // isolated from incidents saved by other tests in the shared database
        var near = NewIncident(muni: muni, lat: Lat + 0.0002);           // ~22 m
        var nearer = NewIncident(muni: muni, lat: Lat + 0.0001);         // ~11 m
        var far = NewIncident(muni: muni, lat: Lat + 0.01);              // ~1.1 km
        var otherCategory = NewIncident(muni: muni, c: IncidentCategory.Water);
        var otherMunicipality = NewIncident(muni: Guid.NewGuid());
        await SaveAsync(near, nearer, far, otherCategory, otherMunicipality);

        await using var db = fx.CreateContext();
        var repo = new IncidentRepository(db);
        var result = await repo.FindDuplicateCandidatesAsync(muni, IncidentCategory.Roads, Lat, Lon);

        Assert.Equal(new[] { nearer.Id, near.Id }, result.Select(r => r.Incident.Id).ToArray());
    }

    [Fact]
    public async Task ConcurrentStateChanges_ThrowConcurrencyException()
    {
        var incident = NewIncident();
        await SaveAsync(incident);

        await using var first = fx.CreateContext();
        await using var second = fx.CreateContext();
        var a = await first.Incidents.SingleAsync(i => i.Id == incident.Id);
        var b = await second.Incidents.SingleAsync(i => i.Id == incident.Id);

        a.Verify(Resident());
        b.Verify(Resident());

        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }
}
