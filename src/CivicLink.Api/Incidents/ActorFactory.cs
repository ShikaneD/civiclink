using System.Security.Claims;
using CivicLink.Domain;

namespace CivicLink.Api.Incidents;

public static class ActorFactory
{
    /// <summary>Builds the domain actor from the validated JWT claims. Returns null if claims are missing or malformed.</summary>
    public static Actor? From(ClaimsPrincipal user)
    {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var id)) return null;
        if (!Enum.TryParse<Role>(user.FindFirst("role")?.Value, out var role)) return null;
        Guid? municipalityId = Guid.TryParse(user.FindFirst("municipality_id")?.Value, out var m) ? m : null;
        return new Actor(id, role, municipalityId);
    }
}
