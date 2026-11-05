using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace HQSCare.Infrastructure.Services;

internal sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid Id => IdOrNull ?? throw new InvalidOperationException("User is not authenticated.");

    public Guid SessionId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user is null)
            {
                throw new InvalidOperationException("User is not authenticated.");
            }

            var sidClaim = user.FindFirst(CustomClaimTypes.SessionId);
            if (sidClaim is not null && Guid.TryParse(sidClaim.Value, out var sessionId) && sessionId != Guid.Empty)
            {
                return sessionId;
            }

            throw new InvalidOperationException("User session is not authenticated or 'sid' claim is missing.");
        }
    }

    public Guid? IdOrNull => httpContextAccessor.HttpContext?.User.GetUserIdOrNull();

    public bool IsInRole(string role) =>
        httpContextAccessor.HttpContext?.User.IsInRole(role) ?? false;
}
