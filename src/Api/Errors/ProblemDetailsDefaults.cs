using HQSCare.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Errors;

public static class ProblemDetailsDefaults
{
    public const string Rfc9457Type = "https://datatracker.ietf.org/doc/html/rfc9457";
    public const string ProblemJsonMediaType = "application/problem+json";

    public static void Apply(ProblemDetails problemDetails, HttpContext httpContext, string? defaultErrorCode = null)
    {
        problemDetails.Type = Rfc9457Type;
        problemDetails.Extensions["traceId"] = httpContext.GetTraceId();

        if (defaultErrorCode is not null)
        {
            problemDetails.Extensions["errorCode"] = defaultErrorCode;
        }
        else if (!problemDetails.Extensions.ContainsKey("errorCode"))
        {
            problemDetails.Extensions["errorCode"] = problemDetails.Status switch
            {
                StatusCodes.Status404NotFound => ApiErrorCodes.EndpointNotFound,
                StatusCodes.Status405MethodNotAllowed => ApiErrorCodes.MethodNotAllowed,
                StatusCodes.Status415UnsupportedMediaType => ApiErrorCodes.UnsupportedMediaType,
                >= 500 => ApiErrorCodes.UnexpectedError,
                >= 400 => ApiErrorCodes.InvalidInput,
                _ => ApiErrorCodes.UnexpectedError,
            };
        }
    }
}
