using System.Globalization;
using System.Text.Encodings.Web;
using HQSCare.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Authentication;

internal sealed class RevocationJwtBearerHandler(
    IOptionsMonitor<JwtBearerOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : JwtBearerHandler(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var result = await base.HandleAuthenticateAsync();
        if (!result.Succeeded || result.Principal is null)
        {
            return result;
        }

        var principal = result.Principal;

        var userId = principal.GetUserIdOrNull();
        if (userId is null || userId == Guid.Empty)
        {
            return AuthenticateResult.Fail("Missing or invalid 'sub' claim.");
        }

        var sidClaim = principal.FindFirst(CustomClaimTypes.SessionId);
        if (sidClaim is null || !Guid.TryParse(sidClaim.Value, out var sessionId) || sessionId == Guid.Empty)
        {
            return AuthenticateResult.Fail("Missing or invalid 'sid' claim.");
        }

        var iatMsClaim = principal.FindFirst(CustomClaimTypes.IssuedAtMilliseconds);
        if (iatMsClaim is null || !long.TryParse(iatMsClaim.Value, CultureInfo.InvariantCulture, out var iatMs) || iatMs <= 0)
        {
            return AuthenticateResult.Fail("Missing or invalid 'iat_ms' claim.");
        }

        var tokenRevocationService = Context.RequestServices.GetRequiredService<ITokenRevocationService>();
        var isRevoked = await tokenRevocationService.IsAccessTokenRevokedAsync(userId.Value, sessionId, iatMs, Context.RequestAborted);
        if (isRevoked)
        {
            return AuthenticateResult.Fail("Token has been revoked.");
        }

        return result;
    }
}
