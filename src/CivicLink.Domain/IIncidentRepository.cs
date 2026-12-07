namespace CivicLink.Domain;

/// <summary>Persistence boundary for the Incident aggregate. Implemented in CivicLink.Infrastructure.</summary>
public interface IIncidentRepository
{
    Task<Incident?> GetAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(Incident incident, CancellationToken ct = default);

    /// <summary>Open, visible incidents of the same category within the radius, nearest first. Spatial filter runs in SQL Server.</summary>
    Task<IReadOnlyList<DuplicateCandidate>> FindDuplicateCandidatesAsync(
        Guid municipalityId, IncidentCategory category, double latitude, double longitude,
        double radiusMetres = DuplicateDetector.DefaultRadiusMetres, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
