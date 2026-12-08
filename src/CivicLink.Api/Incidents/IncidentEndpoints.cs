using System.Security.Claims;
using CivicLink.Domain;

namespace CivicLink.Api.Incidents;

public static class IncidentEndpoints
{
    public static IEndpointRouteBuilder MapIncidentEndpoints(this IEndpointRouteBuilder app)
    {
        var incidents = app.MapGroup("/api/incidents")
            .RequireAuthorization()
            .AddEndpointFilter<DomainErrorFilter>();

        incidents.MapGet("/nearby", NearbyAsync);
        incidents.MapGet("/{id:guid}", GetAsync);

        var writes = incidents.MapGroup("").RequireRateLimiting("write");
        writes.MapPost("/", CreateAsync);
        writes.MapPost("/{id:guid}/reports", AddReportAsync);
        writes.MapPost("/{id:guid}/verify", VerifyAsync);
        writes.MapPost("/{id:guid}/references", AddReferenceAsync);
        writes.MapPost("/{id:guid}/acknowledge", AcknowledgeAsync);
        writes.MapPost("/{id:guid}/assign", AssignAsync);
        writes.MapPost("/{id:guid}/start", StartAsync);
        writes.MapPost("/{id:guid}/moderation", ModerateAsync);
        writes.MapPost("/{id:guid}/merge", MergeAsync);
        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateIncidentRequest req, ClaimsPrincipal user, IIncidentRepository repo, TimeProvider clock, CancellationToken ct)
    {
        if (ActorFactory.From(user) is not { } actor) return Results.Unauthorized();

        var errors = new Dictionary<string, string[]>();
        var municipality = KnownMunicipalities.FindByCode(req.MunicipalityCode);
        if (municipality is null) errors["municipalityCode"] = ["Unknown municipality code."];
        if (!TryParseCategory(req.Category, out var category)) errors["category"] = ["Unknown category."];
        if (req.Latitude is null || req.Longitude is null) errors["location"] = ["Latitude and longitude are required."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var incident = Incident.Create(Guid.NewGuid(), actor, municipality!.Id, null, category,
            req.Latitude!.Value, req.Longitude!.Value, req.Description ?? "", clock.GetUtcNow().UtcDateTime);
        await repo.AddAsync(incident, ct);
        await repo.SaveChangesAsync(ct);
        return Results.Created($"/api/incidents/{incident.Id}", IncidentMapper.ToView(incident));
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, IIncidentRepository repo, CancellationToken ct)
    {
        if (ActorFactory.From(user) is not { } actor) return Results.Unauthorized();
        var incident = await FindVisibleAsync(repo, id, actor, ct);
        return incident is null ? Results.NotFound() : Results.Ok(IncidentMapper.ToView(incident));
    }

    /// <summary>Duplicate suggestions to show before a resident creates a new incident.</summary>
    private static async Task<IResult> NearbyAsync(
        string? municipalityCode, string? category, double? latitude, double? longitude, double? radiusMetres,
        IIncidentRepository repo, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var municipality = KnownMunicipalities.FindByCode(municipalityCode);
        if (municipality is null) errors["municipalityCode"] = ["Unknown municipality code."];
        if (!TryParseCategory(category, out var parsed)) errors["category"] = ["Unknown category."];
        if (latitude is null || longitude is null) errors["location"] = ["Latitude and longitude are required."];
        else if (!Incident.IsWithinSouthAfrica(latitude.Value, longitude.Value)) errors["location"] = ["Location must be within South Africa."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var radius = Math.Clamp(radiusMetres ?? DuplicateDetector.DefaultRadiusMetres, 1, 500);
        var found = await repo.FindDuplicateCandidatesAsync(municipality!.Id, parsed, latitude!.Value, longitude!.Value, radius, ct);
        return Results.Ok(found.Select(c => new NearbyView(
            c.Incident.Id, Math.Round(c.DistanceMetres, 1), c.Incident.Status.ToString(), c.Incident.Reports.Count)));
    }

    private static Task<IResult> AddReportAsync(Guid id, AddReportRequest req, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) =>
            i.AddReport(a, req.Description ?? "", i.Latitude, i.Longitude, clock.GetUtcNow().UtcDateTime));

    private static Task<IResult> VerifyAsync(Guid id, ClaimsPrincipal user, IIncidentRepository repo, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) => i.Verify(a));

    private static Task<IResult> AddReferenceAsync(Guid id, ReferenceRequest req, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) =>
        {
            if (!Enum.TryParse<OfficialChannel>(req.Channel, true, out var channel) || !Enum.IsDefined(channel))
                throw new DomainException("invalid_channel", "Unknown official channel.");
            i.AddOfficialReference(a, channel, req.Number ?? "", clock.GetUtcNow().UtcDateTime);
        });

    private static Task<IResult> AcknowledgeAsync(Guid id, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) => i.Acknowledge(a, clock.GetUtcNow().UtcDateTime));

    private static Task<IResult> AssignAsync(Guid id, AssignRequest req, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) =>
            i.Assign(a, req.DepartmentId ?? throw new DomainException("required", "departmentId is required."),
                req.FieldWorkerId, clock.GetUtcNow().UtcDateTime));

    private static Task<IResult> StartAsync(Guid id, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) => i.StartWork(a, clock.GetUtcNow().UtcDateTime));

    private static Task<IResult> ModerateAsync(Guid id, ModerateRequest req, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct) =>
        ActAsync(id, user, repo, ct, (i, a) =>
            i.Moderate(a, req.Hide ?? throw new DomainException("required", "hide is required."),
                req.Reason ?? "", clock.GetUtcNow().UtcDateTime));

    private static async Task<IResult> MergeAsync(Guid id, MergeRequest req, ClaimsPrincipal user,
        IIncidentRepository repo, TimeProvider clock, CancellationToken ct)
    {
        if (ActorFactory.From(user) is not { } actor) return Results.Unauthorized();
        if (req.PrimaryId is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["primaryId"] = ["primaryId is required."] });

        var duplicate = await FindVisibleAsync(repo, id, actor, ct);
        var primary = await FindVisibleAsync(repo, req.PrimaryId.Value, actor, ct);
        if (duplicate is null || primary is null) return Results.NotFound();

        duplicate.MergeInto(primary, actor, clock.GetUtcNow().UtcDateTime);
        await repo.SaveChangesAsync(ct);
        return Results.Ok(IncidentMapper.ToView(primary));
    }

    /// <summary>Loads the incident, applies a domain action as the authenticated actor, saves and returns the view.</summary>
    private static async Task<IResult> ActAsync(
        Guid id, ClaimsPrincipal user, IIncidentRepository repo, CancellationToken ct, Action<Incident, Actor> action)
    {
        if (ActorFactory.From(user) is not { } actor) return Results.Unauthorized();
        var incident = await FindVisibleAsync(repo, id, actor, ct);
        if (incident is null) return Results.NotFound();

        action(incident, actor);
        await repo.SaveChangesAsync(ct);
        return Results.Ok(IncidentMapper.ToView(incident));
    }

    /// <summary>Hidden incidents look non-existent to everyone except moderators and platform admins.</summary>
    private static async Task<Incident?> FindVisibleAsync(IIncidentRepository repo, Guid id, Actor actor, CancellationToken ct)
    {
        var incident = await repo.GetAsync(id, ct);
        if (incident is null) return null;
        var canSeeHidden = actor.Role is Role.CommunityModerator or Role.PlatformAdministrator;
        return incident.IsHidden && !canSeeHidden ? null : incident;
    }

    private static bool TryParseCategory(string? value, out IncidentCategory category) =>
        Enum.TryParse(value, true, out category) && Enum.IsDefined(category);
}