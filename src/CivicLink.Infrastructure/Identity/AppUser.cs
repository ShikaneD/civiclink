using CivicLink.Domain;
using Microsoft.AspNetCore.Identity;

namespace CivicLink.Infrastructure.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";

    /// <summary>Platform role. Self-registration always yields Resident; elevated roles are assigned only by administrators.</summary>
    public Role Role { get; set; } = Role.Resident;

    /// <summary>Set for municipal staff and field workers; scopes what they may act on.</summary>
    public Guid? MunicipalityId { get; set; }

    public DateTime CreatedUtc { get; set; }
}
