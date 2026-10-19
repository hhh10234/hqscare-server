using System.Security.Claims;

namespace HQSCare.Infrastructure.Authentication;

internal static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserIdOrNull(this ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return null;
        }

        var subClaim = principal.FindFirst("sub")
            ?? principal.FindFirst(ClaimTypes.NameIdentifier);

        if (subClaim is not null && Guid.TryParse(subClaim.Value, out var userId))
        {
            return userId;
        }

        return null;
    }
}
