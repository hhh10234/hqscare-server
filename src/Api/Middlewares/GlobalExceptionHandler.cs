using HQSCare.Api.Errors;
using HQSCare.Api.Extensions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Middlewares;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = httpContext.GetTraceId();

        if (exception.Data.Contains("RequestName") && exception.Data["RequestName"] is string requestName)
        {
            logger.LogError(exception, "Unhandled exception for request {RequestName}. TraceId {TraceId}", requestName, traceId);
        }
        else
        {
            logger.LogError(exception, "Unhandled exception. TraceId {TraceId}", traceId);
        }

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred.",
            Detail = "An internal server error occurred while processing your request.",
        };

        ProblemDetailsDefaults.Apply(problemDetails, httpContext, ApiErrorCodes.UnexpectedError);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(problemDetails, options: null, contentType: ProblemDetailsDefaults.ProblemJsonMediaType, cancellationToken: cancellationToken);

        return true;
    }
}
