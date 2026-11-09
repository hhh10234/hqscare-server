using HQSCare.Api.Errors;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Middlewares;

internal sealed class ProblemDetailsAuthorizationMiddlewareResultHandler(
    ILogger<ProblemDetailsAuthorizationMiddlewareResultHandler> logger)
    : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            await WriteProblemDetailsAsync(
                context,
                StatusCodes.Status401Unauthorized,
                "Unauthorized",
                "You are not authorized to access this resource.",
                ApiErrorCodes.Unauthorized);
            return;
        }

        if (authorizeResult.Forbidden)
        {
            var currentUser = context.RequestServices.GetRequiredService<ICurrentUser>();
            var userId = currentUser.IdOrNull ?? Guid.Empty;

            var path = context.Request.Path.Value ?? string.Empty;
            var clientIp = ClientIpFormatter.Format(context.Connection.RemoteIpAddress);

            SecurityLogMessages.AccessDenied(logger, userId, path, clientIp);

            await WriteProblemDetailsAsync(
                context,
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "You do not have permission to perform this action.",
                ApiErrorCodes.Forbidden);
            return;
        }

        var authUser = context.RequestServices.GetRequiredService<ICurrentUser>();
        if (authUser.IdOrNull.HasValue)
        {
            var passwordChangeGateService = context.RequestServices.GetRequiredService<IPasswordChangeGateService>();
            var mustChange = await passwordChangeGateService.MustChangePasswordAsync(authUser.Id, context.RequestAborted);
            if (mustChange && !IsAllowedDuringPasswordChangeGate(context))
            {
                var userId = authUser.Id;
                var path = context.Request.Path.Value ?? string.Empty;
                var clientIp = ClientIpFormatter.Format(context.Connection.RemoteIpAddress);

                SecurityLogMessages.AccessDenied(logger, userId, path, clientIp);

                await WriteProblemDetailsAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "Forbidden",
                    "Password change is required before accessing other resources.",
                    ApiErrorCodes.Forbidden);
                return;
            }
        }

        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool IsAllowedDuringPasswordChangeGate(HttpContext context)
    {
        var path = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        var method = context.Request.Method;

        if (HttpMethods.IsGet(method) && string.Equals(path, "/api/account/me", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (HttpMethods.IsPost(method))
        {
            if (string.Equals(path, "/api/account/change-password", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, "/api/auth/logout", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, "/api/auth/refresh-token", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task WriteProblemDetailsAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail,
        string errorCode)
    {
        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
        };

        ProblemDetailsDefaults.Apply(problemDetails, context, errorCode);

        context.Response.StatusCode = statusCode;

        await context.Response.WriteAsJsonAsync(problemDetails, options: null, contentType: ProblemDetailsDefaults.ProblemJsonMediaType);
    }
}
