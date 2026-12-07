using CivicLink.Domain;
using CivicLink.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace CivicLink.Infrastructure.Repositories;

public sealed class IncidentRepository(CivicLinkDbContext db) : IIncidentRepository
{
    public Task<Incident?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Incidents.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task AddAsync(Incident incident, CancellationToken ct = default) =>
        await db.Incidents.AddAsync(incident, ct);

    public async Task<IReadOnlyList<DuplicateCandidate>> FindDuplicateCandidatesAsync(
        Guid municipalityId, IncidentCategory category, double latitude, double longitude,
        double radiusMetres = DuplicateDetector.DefaultRadiusMetres, CancellationToken ct = default)
    {
        var point = new Point(longitude, latitude) { SRID = CivicLinkDbContext.Wgs84 };

        // Coarse filter in SQL (geography STDistance, metres), then the domain rule decides the final candidates.
        var nearby = await db.Incidents.AsNoTracking()
            .Where(i => i.MunicipalityId == municipalityId
                        && i.Category == category
                        && !i.IsHidden
                        && i.MergedIntoId == null
                        && i.Status != IncidentStatus.ResolutionConfirmed
                        && EF.Property<Point>(i, "Location").Distance(point) <= radiusMetres)
            .ToListAsync(ct);

        return DuplicateDetector.FindCandidates(nearby, category, latitude, longitude, radiusMetres);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
