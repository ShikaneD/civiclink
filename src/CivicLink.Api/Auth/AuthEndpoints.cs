using System.Net.Mail;
using System.Security.Claims;
using CivicLink.Domain;
using CivicLink.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace CivicLink.Api.Auth;

public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);
public sealed record LoginRequest(string? Email, string? Password);
public sealed record RefreshRequest(string? RefreshToken);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").RequireRateLimiting("auth");
        auth.MapPost("/register", RegisterAsync);
        auth.MapPost("/login", LoginAsync);
        auth.MapPost("/refresh", RefreshAsync);
        auth.MapPost("/logout", LogoutAsync);

        app.MapGet("/api/me", (ClaimsPrincipal user) => Results.Ok(new
        {
            id = user.FindFirst("sub")?.Value,
            email = user.FindFirst("email")?.Value,
            role = user.FindFirst("role")?.Value,
            municipalityId = user.FindFirst("municipality_id")?.Value
        })).RequireAuthorization();

        return app;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest req, UserManager<AppUser> users, TokenService tokens, TimeProvider clock, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var email = req.Email?.Trim() ?? "";
        var name = req.DisplayName?.Trim() ?? "";
        if (!IsValidEmail(email)) errors["email"] = ["A valid email address is required."];
        if (name.Length is 0 or > 80) errors["displayName"] = ["Display name must be 1-80 characters."];
        if (string.IsNullOrEmpty(req.Password)) errors["password"] = ["Password is required."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            DisplayName = name,
            Role = Role.Resident, // never taken from the request
            CreatedUtc = clock.GetUtcNow().UtcDateTime
        };

        var result = await users.CreateAsync(user, req.Password!);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
                return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "An account with this email already exists.");
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["password"] = result.Errors.Select(e => e.Description).ToArray()
            });
        }

        return Results.Created("/api/me", await tokens.IssueAsync(user, ct));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest req, UserManager<AppUser> users, TokenService tokens, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(req.Email?.Trim() ?? "");
        if (user is null || await users.IsLockedOutAsync(user)) return Results.Unauthorized();

        if (!await users.CheckPasswordAsync(user, req.Password ?? ""))
        {
            await users.AccessFailedAsync(user);
            return Results.Unauthorized();
        }

        await users.ResetAccessFailedCountAsync(user);
        return Results.Ok(await tokens.IssueAsync(user, ct));
    }

    private static async Task<IResult> RefreshAsync(RefreshRequest req, TokenService tokens, CancellationToken ct)
    {
        var pair = await tokens.RotateAsync(req.RefreshToken ?? "", ct);
        return pair is null ? Results.Unauthorized() : Results.Ok(pair);
    }

    private static async Task<IResult> LogoutAsync(RefreshRequest req, TokenService tokens, CancellationToken ct)
    {
        await tokens.RevokeAsync(req.RefreshToken ?? "", ct);
        return Results.NoContent();
    }

    private static bool IsValidEmail(string email) =>
        email.Length is > 0 and <= 254 && MailAddress.TryCreate(email, out var a) && a.Address == email;
}
