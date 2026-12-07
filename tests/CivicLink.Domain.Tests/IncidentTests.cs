using CivicLink.Domain;

namespace CivicLink.Domain.Tests;

public class IncidentTests
{
    private static readonly Guid Muni = Guid.NewGuid();
    private static readonly DateTime T = new(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);
    private const double Lat = -25.7479, Lon = 28.2293; // Pretoria

    private static Actor Resident() => new(Guid.NewGuid(), Role.Resident);
    private static Actor Official(Guid? m = null) => new(Guid.NewGuid(), Role.MunicipalOfficial, m ?? Muni);
    private static Actor Worker() => new(Guid.NewGuid(), Role.FieldWorker, Muni);
    private static Actor Moderator() => new(Guid.NewGuid(), Role.CommunityModerator);

    private static Incident NewIncident(Actor? reporter = null, IncidentCategory c = IncidentCategory.Roads, double lat = Lat, double lon = Lon) =>
        Incident.Create(Guid.NewGuid(), reporter ?? Resident(), Muni, null, c, lat, lon, "Large pothole", T);

    private static (Incident i, Actor official, Actor worker) InProgress()
    {
        var i = NewIncident(); var o = Official(); var w = Worker();
        i.Acknowledge(o, T); i.Assign(o, Guid.NewGuid(), w.UserId, T); i.StartWork(w, T);
        return (i, o, w);
    }

    private static string Code(Action a) => Assert.Throws<DomainException>(a).Code;

    [Fact] public void Create_RejectsLocationOutsideSouthAfrica() =>
        Assert.Equal("invalid_location", Code(() => NewIncident(lat: 51.5, lon: -0.1)));

    [Fact] public void Create_StartsSubmitted_NotAcknowledged()
    {
        var i = NewIncident();
        Assert.Equal(IncidentStatus.Submitted, i.Status);
        Assert.False(i.IsOfficiallyAcknowledged);
        Assert.Single(i.Reports);
    }

    [Fact] public void Resident_CannotAcknowledge() =>
        Assert.Equal("forbidden", Code(() => NewIncident().Acknowledge(Resident(), T)));

    [Fact] public void OfficialFromOtherMunicipality_CannotAcknowledge() =>
        Assert.Equal("forbidden", Code(() => NewIncident().Acknowledge(Official(Guid.NewGuid()), T)));

    [Fact] public void Official_Acknowledges_AndHistoryRecordsActor()
    {
        var i = NewIncident(); var o = Official();
        i.Acknowledge(o, T);
        Assert.True(i.IsOfficiallyAcknowledged);
        Assert.Equal(o.UserId, i.History[^1].ActorId);
    }

    [Fact] public void ResidentRecordedReference_DoesNotChangeStatus_OrImplyAcknowledgement()
    {
        var i = NewIncident(); var r = Resident();
        Assert.True(i.AddOfficialReference(r, OfficialChannel.TshwaneApp, "SR-123456", T));
        Assert.Equal(IncidentStatus.Submitted, i.Status);
        Assert.False(i.IsOfficiallyAcknowledged);
        Assert.Equal(ReferenceSource.ResidentRecorded, i.References[0].Source);
    }

    [Fact] public void DuplicateReference_IsIgnored()
    {
        var i = NewIncident(); var r = Resident();
        i.AddOfficialReference(r, OfficialChannel.CallCentre, "ABC-1", T);
        Assert.False(i.AddOfficialReference(r, OfficialChannel.CallCentre, "abc-1", T));
        Assert.Single(i.References);
    }

    [Fact] public void InvalidReference_IsRejected() =>
        Assert.Equal("invalid_reference", Code(() => NewIncident().AddOfficialReference(Resident(), OfficialChannel.Email, "<script>", T)));

    [Fact] public void Verify_AuthorCannotVerifyOwn_AndThresholdUsesDistinctUsers()
    {
        var author = Resident(); var i = NewIncident(author);
        Assert.Equal("own_report", Code(() => i.Verify(author)));
        var a = Resident(); var b = Resident(); var c = Resident();
        i.Verify(a); Assert.False(i.Verify(a));
        i.Verify(b);
        Assert.False(i.IsCommunityVerified);
        i.Verify(c);
        Assert.True(i.IsCommunityVerified);
        Assert.Equal(IncidentStatus.Submitted, i.Status); // verification is not acknowledgement
    }

    [Fact] public void Assign_RequiresAcknowledgement() =>
        Assert.Equal("invalid_state", Code(() => NewIncident().Assign(Official(), Guid.NewGuid(), null, T)));

    [Fact] public void StartWork_OnlyAssignedWorker()
    {
        var i = NewIncident(); var o = Official(); var w = Worker();
        i.Acknowledge(o, T); i.Assign(o, Guid.NewGuid(), w.UserId, T);
        Assert.Equal("forbidden", Code(() => i.StartWork(Worker(), T)));
        i.StartWork(w, T);
        Assert.Equal(IncidentStatus.InProgress, i.Status);
    }

    [Fact] public void ReportResolved_RequiresEvidence()
    {
        var (i, _, w) = InProgress();
        Assert.Equal("evidence_required", Code(() => i.ReportResolved(w, 0, "Patched", T)));
    }

    [Fact] public void ResolutionConfirmation_NeedsTwoIndependentResidents()
    {
        var (i, _, w) = InProgress();
        i.ReportResolved(w, 2, "Patched", T);
        Assert.Equal(IncidentStatus.Resolved, i.Status);
        Assert.Equal("not_independent", Code(() => i.ConfirmResolution(new Actor(w.UserId, Role.Resident), T)));
        i.ConfirmResolution(Resident(), T);
        Assert.Equal(IncidentStatus.Resolved, i.Status);
        i.ConfirmResolution(Resident(), T);
        Assert.Equal(IncidentStatus.ResolutionConfirmed, i.Status);
    }

    [Fact] public void Reopen_RequiresReason_AndResetsConfirmations()
    {
        var (i, _, w) = InProgress();
        i.ReportResolved(w, 1, "Patched", T);
        i.ConfirmResolution(Resident(), T);
        Assert.Equal("required", Code(() => i.Reopen(Resident(), " ", T)));
        i.Reopen(Resident(), "Hole is back", T);
        Assert.Equal(IncidentStatus.Reopened, i.Status);
        Assert.Equal(0, i.ResolutionConfirmationCount);
    }

    [Fact] public void HiddenIncident_RejectsFurtherActions()
    {
        var i = NewIncident();
        i.Moderate(Moderator(), true, "Contains personal data", T);
        Assert.Equal("incident_hidden", Code(() => i.Verify(Resident())));
    }

    [Fact] public void Resident_CannotModerate() =>
        Assert.Equal("forbidden", Code(() => NewIncident().Moderate(Resident(), true, "x", T)));

    [Fact] public void Merge_PreservesAllResidentReports()
    {
        var primary = NewIncident(); var dup = NewIncident();
        dup.AddReport(Resident(), "Same hole, worse now", Lat, Lon, T);
        dup.MergeInto(primary, Moderator(), T);
        Assert.Equal(3, primary.Reports.Count);
        Assert.Equal(primary.Id, dup.MergedIntoId);
        Assert.Equal("incident_merged", Code(() => dup.Verify(Resident())));
    }

    [Fact] public void Merge_RejectsDifferentCategory() =>
        Assert.Equal("invalid_merge", Code(() => NewIncident(c: IncidentCategory.Water).MergeInto(NewIncident(), Moderator(), T)));

    [Fact] public void DuplicateDetector_FiltersAndOrders()
    {
        var near = NewIncident(lat: Lat + 0.0002);          // ~22 m
        var nearer = NewIncident(lat: Lat + 0.0001);        // ~11 m
        var far = NewIncident(lat: Lat + 0.01);             // ~1.1 km
        var otherCategory = NewIncident(c: IncidentCategory.Water);
        var hidden = NewIncident(); hidden.Moderate(Moderator(), true, "spam", T);

        var result = DuplicateDetector.FindCandidates([near, nearer, far, otherCategory, hidden], IncidentCategory.Roads, Lat, Lon);

        Assert.Equal(new[] { nearer.Id, near.Id }, result.Select(r => r.Incident.Id).ToArray());
    }

    [Fact] public void Haversine_OneDegreeLatitudeIsAbout111Km() =>
        Assert.InRange(GeoMath.HaversineMetres(0, 0, 1, 0), 111_000, 111_400);
}
