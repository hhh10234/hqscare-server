using HQSCare.Domain.Common;

namespace HQSCare.Api.Errors;

public static class ApiErrorCodes
{
    [ApiErrorMetadata(Description = "The upload payload exceeds the allowed size.", Conditions = "File exceeds 10000000 bytes or request exceeds 10100000 bytes.", Distinctions = "Upload-only size boundary; rejected before streaming response.", DefaultHttpStatus = 413, Location = ErrorPayloadLocation.ErrorCode)]
    public const string PayloadTooLarge = "Storage.PayloadTooLarge";
    [ApiErrorMetadata(
        Description = "Malformed JSON syntax in request body.",
        Conditions = "Request body cannot be parsed as valid JSON.",
        Distinctions = "Distinct from Common.InvalidInputType (valid JSON syntax but type mismatch) and Common.UnsupportedMediaType (Content-Type header not application/json).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InvalidJsonFormat = "Common.InvalidJsonFormat";

    [ApiErrorMetadata(
        Description = "Value could not be converted to the expected target type.",
        Conditions = "A field value in the JSON payload or query string cannot be bound to the target .NET data type.",
        Distinctions = "Distinct from Common.InvalidJsonFormat (valid JSON syntax but schema type mismatch).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InvalidInputType = "Common.InvalidInputType";

    [ApiErrorMetadata(
        Description = "Empty request body, null input, or unclassified model binding error.",
        Conditions = "Request body is missing, null, or triggers unclassified ASP.NET Core model binding failures.",
        Distinctions = "Fallback model binding error code when specific syntax or type error cannot be identified.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string InvalidInput = "Common.InvalidInput";

    [ApiErrorMetadata(
        Description = "An unexpected error occurred while processing the request.",
        Conditions = "Unhandled exception caught by GlobalExceptionHandler or framework 500 error.",
        Distinctions = "Server-side fault; response contains traceId for diagnostics. Does not expose internal exception details to client.",
        DefaultHttpStatus = 500,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string UnexpectedError = "Common.UnexpectedError";

    [ApiErrorMetadata(
        Description = "Rate limit exceeded for the current client IP address.",
        Conditions = "Number of requests within the rate limit window exceeded the configured policy permit limit.",
        Distinctions = "Accompanied by standard Retry-After response header in seconds indicating when to retry.",
        DefaultHttpStatus = 429,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string TooManyRequests = "Common.TooManyRequests";

    [ApiErrorMetadata(
        Description = "The requested route or resource endpoint was not found.",
        Conditions = "Request URL does not match any registered API route or failed route constraint (e.g. non-GUID id).",
        Distinctions = "Distinct from User.NotFound (URL matched but entity does not exist in database).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string EndpointNotFound = "Common.EndpointNotFound";

    [ApiErrorMetadata(
        Description = "HTTP method is not allowed for the requested endpoint.",
        Conditions = "The route exists but does not support the requested HTTP method (e.g. POST to a GET-only endpoint).",
        Distinctions = "Framework routing response for unsupported HTTP verbs.",
        DefaultHttpStatus = 405,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string MethodNotAllowed = "Common.MethodNotAllowed";

    [ApiErrorMetadata(
        Description = "Request Content-Type is not supported by the endpoint.",
        Conditions = "Request payload Content-Type is missing or not supported (e.g. non-JSON body sent to JSON endpoint).",
        Distinctions = "Distinct from Common.InvalidJsonFormat (Content-Type is valid application/json but body content is malformed).",
        DefaultHttpStatus = 415,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string UnsupportedMediaType = "Common.UnsupportedMediaType";

    [ApiErrorMetadata(
        Description = "Authentication is required and has failed or has not yet been provided.",
        Conditions = "Request lacks valid JWT Bearer token, signature is invalid, token expired, or session was revoked.",
        Distinctions = "Distinct from Auth.Forbidden (caller is not authenticated vs caller is authenticated but lacks permission).",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string Unauthorized = "Auth.Unauthorized";

    [ApiErrorMetadata(
        Description = "The authenticated client does not have permission to access this resource.",
        Conditions = "Caller possesses valid authentication credentials but lacks the required role or authorization policy.",
        Distinctions = "Distinct from Auth.Unauthorized (unauthenticated vs unauthorized/forbidden).",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public const string Forbidden = "Auth.Forbidden";
}
