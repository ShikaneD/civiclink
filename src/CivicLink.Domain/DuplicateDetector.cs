namespace CivicLink.Domain;

public sealed record DuplicateCandidate(Incident Incident, double DistanceMetres);

public static class DuplicateDetector
{
    public const double DefaultRadiusMetres = 50;

    /// <summary>Rule-based: same category, still open, visible, not merged, within radius. Nearest first.</summary>
    public static IReadOnlyList<DuplicateCandidate> FindCandidates(
        IEnumerable<Incident> existing, IncidentCategory category, double latitude, double longitude,
        double radiusMetres = DefaultRadiusMetres)
    {
        return existing
            .Where(i => i.Category == category && !i.IsHidden && i.MergedIntoId is null
                        && i.Status != IncidentStatus.ResolutionConfirmed)
            .Select(i => new DuplicateCandidate(i, GeoMath.HaversineMetres(latitude, longitude, i.Latitude, i.Longitude)))
            .Where(c => c.DistanceMetres <= radiusMetres)
            .OrderBy(c => c.DistanceMetres)
            .ToList();
    }
}
