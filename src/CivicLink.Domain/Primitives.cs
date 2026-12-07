namespace CivicLink.Domain;

public enum Role
{
    Resident, CommunityModerator, WardCouncillor, MunicipalOfficial,
    DepartmentAdministrator, FieldWorker, OrganisationAdministrator, PlatformAdministrator
}

public enum IncidentCategory
{
    Water, Electricity, Roads, Traffic, Waste, Sanitation, PublicFacilities, Environmental
}

/// <summary>Operational status. Community verification, moderation and official references are tracked separately.</summary>
public enum IncidentStatus
{
    Submitted, Acknowledged, Assigned, InProgress, Resolved, ResolutionConfirmed, Reopened
}

public enum OfficialChannel { TshwaneApp, ETshwaneWebsite, CallCentre, Email, WhatsApp, Other }

public enum ReferenceSource { ResidentRecorded, OfficialUser }

public sealed record Actor(Guid UserId, Role Role, Guid? MunicipalityId = null);

public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed record ResidentReport(Guid Id, Guid ReporterId, string Description, double Latitude, double Longitude, DateTime CreatedUtc);

public sealed record StatusChange(IncidentStatus? From, IncidentStatus To, Guid ActorId, Role ActorRole, DateTime AtUtc, string? Note);

public sealed record OfficialReference(OfficialChannel Channel, string Number, Guid RecordedBy, ReferenceSource Source, DateTime RecordedUtc);
