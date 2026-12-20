using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace HQSCare.Infrastructure.Services;

internal sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid Id
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (IsWorkerPrincipal(user))
            {
                throw new InvalidOperationException("Worker principals do not have a user Id.");
            }

            return IdOrNull ?? throw new InvalidOperationException("User is not authenticated.");
        }
    }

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

    public Guid? IdOrNull
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            return IsWorkerPrincipal(user) ? null : user.GetUserIdOrNull();
        }
    }

    public ActorContext ActorContext
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return ActorContext.Anonymous;
            }

            var purpose = user.FindFirst("purpose")?.Value;
            if (string.Equals(purpose, Authentication.WorkerPortalSchemes.WorkerJoin, StringComparison.Ordinal))
            {
                return TryParseGuidClaim(user, "sid", out var sid)
                    && TryParseGuidClaim(user, "taskId", out var taskId)
                    && int.TryParse(user.FindFirst("generation")?.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var generation)
                    ? ActorContext.WorkerJoin(sid, taskId, generation)
                    : ActorContext.Anonymous;
            }

            if (string.Equals(purpose, Authentication.WorkerPortalSchemes.WorkerRecovery, StringComparison.Ordinal))
            {
                return TryParseGuidClaim(user, "sid", out var sid)
                    && TryParseGuidClaim(user, "requestId", out var requestId)
                    && TryParseGuidClaim(user, "taskId", out var taskId)
                    && int.TryParse(user.FindFirst("generation")?.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var generation)
                    ? ActorContext.WorkerRecovery(sid, requestId, taskId, generation)
                    : ActorContext.Anonymous;
            }

            if (string.Equals(purpose, Authentication.WorkerPortalSchemes.WorkerTask, StringComparison.Ordinal))
            {
                return TryParseGuidClaim(user, "workerId", out var workerId)
                    && TryParseGuidClaim(user, "sid", out var sid)
                    && TryParseGuidClaim(user, "taskId", out var taskId)
                    && int.TryParse(user.FindFirst("generation")?.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var generation)
                    ? ActorContext.WorkerTask(workerId, sid, taskId, generation)
                    : ActorContext.Anonymous;
            }

            if (IsWorkerPrincipal(user))
            {
                return ActorContext.Anonymous;
            }

            var userId = user.GetUserIdOrNull();
            return userId.HasValue
                ? ActorContext.User(userId.Value, SessionId)
                : ActorContext.Anonymous;
        }
    }

    public bool IsInRole(string role) =>
        httpContextAccessor.HttpContext?.User.IsInRole(role) ?? false;

    private static bool IsWorkerPrincipal(System.Security.Claims.ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return false;
        }

        var purpose = user.FindFirst("purpose")?.Value;
        if (purpose is Authentication.WorkerPortalSchemes.WorkerJoin
            or Authentication.WorkerPortalSchemes.WorkerRecovery
            or Authentication.WorkerPortalSchemes.WorkerTask)
        {
            return true;
        }

        return user.Identity?.AuthenticationType is Authentication.WorkerPortalSchemes.WorkerJoin
            or Authentication.WorkerPortalSchemes.WorkerRecovery
            or Authentication.WorkerPortalSchemes.WorkerTask;
    }

    private static bool TryParseGuidClaim(System.Security.Claims.ClaimsPrincipal user, string claimType, out Guid value)
    {
        value = Guid.Empty;
        var raw = user.FindFirst(claimType)?.Value;
        return !string.IsNullOrWhiteSpace(raw) && Guid.TryParse(raw, out value);
    }
}
