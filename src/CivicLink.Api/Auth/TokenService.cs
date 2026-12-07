using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CivicLink.Infrastructure.Identity;
using CivicLink.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CivicLink.Api.Auth;

public sealed record TokenPair(string AccessToken, string RefreshToken, int ExpiresInSeconds);

public sealed class TokenService(
    IOptions<JwtOptions> options, CivicLinkDbContext db, UserManager<AppUser> users, TimeProvider clock)
{
    private readonly JwtOptions _o = options.Value;

    public async Task<TokenPair> IssueAsync(AppUser user, CancellationToken ct)
    {
        var pair = Create(user, Guid.NewGuid(), Now());
        await db.SaveChangesAsync(ct);
        return pair;
    }

    /// <summary>Rotates a refresh token. Presenting an already-used token revokes the whole family (theft detection).</summary>
    public async Task<TokenPair?> RotateAsync(string rawToken, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return null;

        var now = Now();
        if (token.RevokedUtc is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, now, ct);
            return null;
        }
        if (token.ExpiresUtc <= now) return null;

        var user = await users.FindByIdAsync(token.UserId.ToString());
        if (user is null || await users.IsLockedOutAsync(user)) return null;

        token.RevokedUtc = now;
        var pair = Create(user, token.FamilyId, now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null; // lost a race with another refresh using the same token
        }
        return pair;
    }

    public async Task RevokeAsync(string rawToken, CancellationToken ct)
    {
        var hash = Hash(rawToken);
        var familyId = await db.RefreshTokens.Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId).FirstOrDefaultAsync(ct);
        if (familyId is { } id) await RevokeFamilyAsync(id, Now(), ct);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now), ct);

    private TokenPair Create(AppUser user, Guid familyId, DateTime now)
    {
        var raw = WebEncoders(RandomNumberGenerator.GetBytes(32));
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = Hash(raw),
            CreatedUtc = now,
            ExpiresUtc = now.AddDays(_o.RefreshTokenDays)
        });
        return new TokenPair(CreateAccessToken(user, now), raw, _o.AccessTokenMinutes * 60);
    }

    private string CreateAccessToken(AppUser user, DateTime now)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new("role", user.Role.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (user.MunicipalityId is { } m) claims.Add(new Claim("municipality_id", m.ToString()));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _o.Issuer,
            Audience = _o.Audience,
            NotBefore = now,
            IssuedAt = now,
            Expires = now.AddMinutes(_o.AccessTokenMinutes),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.SigningKey)), SecurityAlgorithms.HmacSha256)
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private static string WebEncoders(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
