using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Logging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HQSCare.Api.RateLimiting;

public static class RateLimitRejectedHandler
{
    public static async ValueTask HandleAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("HQSCare.Api.RateLimiting");
        var endpoint = context.HttpContext.GetEndpoint();
        var policyName = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? "unknown";
        var path = context.HttpContext.Request.Path.Value ?? string.Empty;
        var clientIp = ClientIpFormatter.Format(context.HttpContext.Connection.RemoteIpAddress);

        SecurityLogMessages.RateLimitRejected(logger, policyName, path, clientIp);

        context.HttpContext.Response.ContentType = ProblemDetailsDefaults.ProblemJsonMediaType;

        var retryAfter = TimeSpan.FromSeconds(60);
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfterSpan))
        {
            retryAfter = retryAfterSpan;
        }

        var retrySeconds = (int)Math.Ceiling(retryAfter.TotalSeconds);
        context.HttpContext.Response.Headers.RetryAfter = retrySeconds.ToString(CultureInfo.InvariantCulture);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = "Too many requests. Please try again later.",
        };

        ProblemDetailsDefaults.Apply(problem, context.HttpContext, ApiErrorCodes.TooManyRequests);

        await context.HttpContext.Response.WriteAsJsonAsync(
            problem,
            options: (JsonSerializerOptions?)null,
            contentType: ProblemDetailsDefaults.ProblemJsonMediaType,
            cancellationToken: cancellationToken);
    }
}
