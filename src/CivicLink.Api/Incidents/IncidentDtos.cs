using CivicLink.Domain;

namespace CivicLink.Api.Incidents;

public sealed record CreateIncidentRequest(string? MunicipalityCode, string? Category, double? Latitude, double? Longitude, string? Description);
public sealed record AddReportRequest(string? Description);
public sealed record ReferenceRequest(string? Channel, string? Number);
public sealed record AssignRequest(Guid? DepartmentId, Guid? FieldWorkerId);
public sealed record ModerateRequest(bool? Hide, string? Reason);
public sealed record MergeRequest(Guid? PrimaryId);

public sealed record ReportView(string Description, DateTime CreatedUtc);
public sealed record ReferenceView(string Channel, string Number, string RecordedBy, DateTime RecordedUtc);
public sealed record HistoryView(string? From, string To, string ActorRole, DateTime AtUtc, string? Note);
public sealed record NearbyView(Guid Id, double DistanceMetres, string Status, int ReportCount);

/// <summary>Public-facing incident representation. Never includes user IDs, emails or other personal data.</summary>
public sealed record IncidentView(
    Guid Id, string? MunicipalityCode, string Category, string Status,
    double Latitude, double Longitude, DateTime CreatedUtc,
    bool IsCommunityVerified, int VerificationCount, bool IsOfficiallyAcknowledged,
    int ResolutionConfirmationCount, Guid? MergedIntoId,
    IReadOnlyList<ReportView> Reports, IReadOnlyList<ReferenceView> References, IReadOnlyList<HistoryView> History);

public static class IncidentMapper
{
    public static IncidentView ToView(Incident i) => new(
        i.Id, KnownMunicipalities.FindById(i.MunicipalityId)?.Code, i.Category.ToString(), i.Status.ToString(),
        i.Latitude, i.Longitude, i.CreatedUtc,
        i.IsCommunityVerified, i.VerificationCount, i.IsOfficiallyAcknowledged,
        i.ResolutionConfirmationCount, i.MergedIntoId,
        i.Reports.Select(r => new ReportView(r.Description, r.CreatedUtc)).ToList(),
        // RecordedBy shows only the source kind (ResidentRecorded / OfficialUser), not who.
        i.References.Select(r => new ReferenceView(r.Channel.ToString(), r.Number, r.Source.ToString(), r.RecordedUtc)).ToList(),
        i.History.Select(h => new HistoryView(h.From?.ToString(), h.To.ToString(), h.ActorRole.ToString(), h.AtUtc, h.Note)).ToList());
}
