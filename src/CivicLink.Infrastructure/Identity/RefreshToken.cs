namespace CivicLink.Infrastructure.Identity;

/// <summary>Only a SHA-256 hash of the token is stored. Tokens rotate on use and belong to a family for reuse detection.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? RevokedUtc { get; set; }
}
