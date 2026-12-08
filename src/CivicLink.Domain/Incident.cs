using System.Text.RegularExpressions;

namespace CivicLink.Domain;

public sealed partial class Incident
{
    public const int CommunityVerificationThreshold = 3;
    public const int ResolutionConfirmationThreshold = 2;

    private readonly List<ResidentReport> _reports = [];
    private readonly List<OfficialReference> _references = [];
    private readonly List<StatusChange> _history = [];
    private readonly HashSet<Guid> _verifiers = [];
    private readonly HashSet<Guid> _resolutionConfirmers = [];

    public Guid Id { get; }
    public Guid MunicipalityId { get; }
    public Guid? WardId { get; }
    public IncidentCategory Category { get; }
    public double Latitude { get; }
    public double Longitude { get; }
    public Guid ReporterId { get; }
    public DateTime CreatedUtc { get; }
    public IncidentStatus Status { get; private set; } = IncidentStatus.Submitted;
    public Guid? AssignedDepartmentId { get; private set; }
    public Guid? AssignedFieldWorkerId { get; private set; }
    public Guid? AcknowledgedByUserId { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public bool IsHidden { get; private set; }
    public Guid? MergedIntoId { get; private set; }

    public IReadOnlyList<ResidentReport> Reports => _reports;
    public IReadOnlyList<OfficialReference> References => _references;
    public IReadOnlyList<StatusChange> History => _history;
    public int VerificationCount => _verifiers.Count;
    public int ResolutionConfirmationCount => _resolutionConfirmers.Count;
    public bool IsCommunityVerified => _verifiers.Count >= CommunityVerificationThreshold;
    /// <summary>True only when a municipal user (not a resident) has acknowledged it.</summary>
    public bool IsOfficiallyAcknowledged => AcknowledgedByUserId is not null;

    private Incident(Guid id, Guid municipalityId, Guid? wardId, IncidentCategory category,
        double lat, double lon, Guid reporterId, DateTime now)
    {
        Id = id; MunicipalityId = municipalityId; WardId = wardId; Category = category;
        Latitude = lat; Longitude = lon; ReporterId = reporterId; CreatedUtc = now;
    }

    /// <summary>Required by EF Core to materialise the aggregate. Not for application use.</summary>
    private Incident() { }

    /// <summary>Coarse South Africa bounding box. Precise municipal containment is a spatial query.</summary>
    public static bool IsWithinSouthAfrica(double latitude, double longitude) =>
        latitude is >= -35.0 and <= -22.0 && longitude is >= 16.0 and <= 33.0;

    public static Incident Create(Guid id, Actor reporter, Guid municipalityId, Guid? wardId,
        IncidentCategory category, double latitude, double longitude, string description, DateTime nowUtc)
    {
        if (!IsWithinSouthAfrica(latitude, longitude))
            throw new DomainException("invalid_location", "Location must be within South Africa.");
        var text = RequireText(description, "description", 2000);
        var incident = new Incident(id, municipalityId, wardId, category, latitude, longitude, reporter.UserId, nowUtc);
        incident._reports.Add(new ResidentReport(Guid.NewGuid(), reporter.UserId, text, latitude, longitude, nowUtc));
        incident._history.Add(new StatusChange(null, IncidentStatus.Submitted, reporter.UserId, reporter.Role, nowUtc, "Submitted"));
        return incident;
    }

    public void AddReport(Actor actor, string description, double latitude, double longitude, DateTime now)
    {
        EnsureActive();
        var text = RequireText(description, "description", 2000);
        _reports.Add(new ResidentReport(Guid.NewGuid(), actor.UserId, text, latitude, longitude, now));
    }

    /// <summary>Community verification. Does not change operational status or imply any municipal acknowledgement.</summary>
    public bool Verify(Actor actor)
    {
        EnsureActive();
        if (actor.Role is not (Role.Resident or Role.CommunityModerator))
            throw new DomainException("forbidden", "Only residents and community moderators can verify.");
        if (actor.UserId == ReporterId)
            throw new DomainException("own_report", "You cannot verify your own report.");
        if (Status is IncidentStatus.Resolved or IncidentStatus.ResolutionConfirmed)
            throw new DomainException("invalid_state", "Resolved incidents cannot be verified.");
        return _verifiers.Add(actor.UserId);
    }

    /// <summary>Records a reference from an official channel. Never changes status; it is evidence, not acknowledgement.</summary>
    public bool AddOfficialReference(Actor actor, OfficialChannel channel, string number, DateTime now)
    {
        EnsureActive();
        var isStaff = IsMunicipalStaff(actor);
        if (!isStaff && actor.Role is not (Role.Resident or Role.CommunityModerator))
            throw new DomainException("forbidden", "Not permitted to record an official reference.");
        var n = number?.Trim() ?? "";
        if (!ReferencePattern().IsMatch(n))
            throw new DomainException("invalid_reference", "Reference must be 3-64 letters, digits or - _ / . and spaces.");
        if (_references.Any(r => r.Channel == channel && string.Equals(r.Number, n, StringComparison.OrdinalIgnoreCase)))
            return false;
        _references.Add(new OfficialReference(channel, n, actor.UserId,
            isStaff ? ReferenceSource.OfficialUser : ReferenceSource.ResidentRecorded, now));
        return true;
    }

    public void Acknowledge(Actor actor, DateTime now)
    {
        EnsureActive(); RequireStaff(actor);
        if (Status is not (IncidentStatus.Submitted or IncidentStatus.Reopened)) throw InvalidState("acknowledge");
        AcknowledgedByUserId = actor.UserId;
        Transition(IncidentStatus.Acknowledged, actor, now, null);
    }

    public void Assign(Actor actor, Guid departmentId, Guid? fieldWorkerId, DateTime now)
    {
        EnsureActive(); RequireStaff(actor);
        if (Status is not (IncidentStatus.Acknowledged or IncidentStatus.Assigned or IncidentStatus.Reopened))
            throw InvalidState("assign");
        if (!IsOfficiallyAcknowledged) throw InvalidState("assign an unacknowledged incident");
        AssignedDepartmentId = departmentId; AssignedFieldWorkerId = fieldWorkerId;
        Transition(IncidentStatus.Assigned, actor, now, null);
    }

    public void StartWork(Actor actor, DateTime now)
    {
        EnsureActive(); RequireWorkerOrStaff(actor);
        if (Status != IncidentStatus.Assigned) throw InvalidState("start work");
        Transition(IncidentStatus.InProgress, actor, now, null);
    }

    public void ReportResolved(Actor actor, int evidenceCount, string note, DateTime now)
    {
        EnsureActive(); RequireWorkerOrStaff(actor);
        if (Status != IncidentStatus.InProgress) throw InvalidState("report resolution");
        if (evidenceCount < 1) throw new DomainException("evidence_required", "Resolution needs at least one evidence item.");
        ResolvedByUserId = actor.UserId;
        _resolutionConfirmers.Clear();
        Transition(IncidentStatus.Resolved, actor, now, RequireText(note, "note", 1000));
    }

    /// <summary>Independent confirmation by residents who are neither the resolver nor the assigned worker.</summary>
    public bool ConfirmResolution(Actor actor, DateTime now)
    {
        EnsureActive();
        if (Status != IncidentStatus.Resolved) throw InvalidState("confirm resolution");
        if (actor.Role is not (Role.Resident or Role.CommunityModerator))
            throw new DomainException("forbidden", "Only residents and community moderators can confirm.");
        if (actor.UserId == ResolvedByUserId || actor.UserId == AssignedFieldWorkerId)
            throw new DomainException("not_independent", "Confirmation must be independent of the resolver.");
        var added = _resolutionConfirmers.Add(actor.UserId);
        if (_resolutionConfirmers.Count >= ResolutionConfirmationThreshold)
            Transition(IncidentStatus.ResolutionConfirmed, actor, now, "Independently confirmed");
        return added;
    }

    public void Reopen(Actor actor, string reason, DateTime now)
    {
        EnsureActive();
        if (!IsMunicipalStaff(actor) && actor.Role is not (Role.Resident or Role.CommunityModerator))
            throw new DomainException("forbidden", "Not permitted to reopen.");
        if (Status is not (IncidentStatus.Resolved or IncidentStatus.ResolutionConfirmed)) throw InvalidState("reopen");
        var text = RequireText(reason, "reason", 1000);
        _resolutionConfirmers.Clear(); ResolvedByUserId = null;
        Transition(IncidentStatus.Reopened, actor, now, text);
    }

    /// <summary>Platform moderation. Independent of operational status.</summary>
    public void Moderate(Actor actor, bool hide, string reason, DateTime now)
    {
        if (actor.Role is not (Role.CommunityModerator or Role.PlatformAdministrator))
            throw new DomainException("forbidden", "Only moderators can moderate.");
        IsHidden = hide;
        _history.Add(new StatusChange(Status, Status, actor.UserId, actor.Role, now,
            $"{(hide ? "Hidden" : "Restored")}: {RequireText(reason, "reason", 500)}"));
    }

    /// <summary>Merges this duplicate into <paramref name="primary"/>. Every resident report is preserved.</summary>
    public void MergeInto(Incident primary, Actor actor, DateTime now)
    {
        EnsureActive(); primary.EnsureActive();
        if (!(actor.Role is Role.CommunityModerator or Role.PlatformAdministrator) && !IsMunicipalStaff(actor))
            throw new DomainException("forbidden", "Not permitted to merge incidents.");
        if (ReferenceEquals(this, primary)) throw new DomainException("invalid_merge", "Cannot merge into itself.");
        if (MunicipalityId != primary.MunicipalityId || Category != primary.Category)
            throw new DomainException("invalid_merge", "Incidents must share municipality and category.");
        if (Status is not (IncidentStatus.Submitted or IncidentStatus.Acknowledged))
            throw InvalidState("merge");
        primary._reports.AddRange(_reports);
        foreach (var v in _verifiers) primary._verifiers.Add(v);
        foreach (var r in _references)
            if (!primary._references.Any(p => p.Channel == r.Channel && string.Equals(p.Number, r.Number, StringComparison.OrdinalIgnoreCase)))
                primary._references.Add(r);
        MergedIntoId = primary.Id;
        _history.Add(new StatusChange(Status, Status, actor.UserId, actor.Role, now, $"Merged into {primary.Id}"));
    }

    private bool IsMunicipalStaff(Actor a) =>
        a.Role is Role.MunicipalOfficial or Role.DepartmentAdministrator && a.MunicipalityId == MunicipalityId;

    private void RequireStaff(Actor a)
    {
        if (!IsMunicipalStaff(a))
            throw new DomainException("forbidden", "Only municipal staff of this municipality can perform this action.");
    }

    private void RequireWorkerOrStaff(Actor a)
    {
        var isAssignedWorker = a.Role == Role.FieldWorker && AssignedFieldWorkerId == a.UserId;
        if (!isAssignedWorker && !IsMunicipalStaff(a))
            throw new DomainException("forbidden", "Only the assigned field worker or municipal staff can perform this action.");
    }

    private void EnsureActive()
    {
        if (IsHidden) throw new DomainException("incident_hidden", "Incident is hidden by moderation.");
        if (MergedIntoId is not null) throw new DomainException("incident_merged", "Incident was merged into another.");
    }

    private DomainException InvalidState(string action) =>
        new("invalid_state", $"Cannot {action} while status is {Status}.");

    private void Transition(IncidentStatus to, Actor actor, DateTime now, string? note)
    {
        _history.Add(new StatusChange(Status, to, actor.UserId, actor.Role, now, note));
        Status = to;
    }

    private static string RequireText(string? value, string field, int max)
    {
        var t = value?.Trim() ?? "";
        if (t.Length == 0) throw new DomainException("required", $"{field} is required.");
        if (t.Length > max) throw new DomainException("too_long", $"{field} must be at most {max} characters.");
        return t;
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_/\. ]{3,64}$")]
    private static partial Regex ReferencePattern();
}