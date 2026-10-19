namespace HQSCare.Api.OpenApi;

public static class OpenApiCommonProfiles
{
    public static Dictionary<string, ErrorCatalogProfileEntry> GetProfiles()
    {
        return new Dictionary<string, ErrorCatalogProfileEntry>(StringComparer.Ordinal)
        {
            ["common-model-binding-body"] = new()
            {
                Name = "common-model-binding-body",
                Description = "ASP.NET Core Model Binding failures for actions accepting a JSON request body.",
                HttpStatus = 400,
                Codes =
                [
                    new() { Code = "Common.ValidationFailed", Location = "errorCode", DefaultHttpStatus = 400 },
                    new() { Code = "Common.InvalidJsonFormat", Location = "validationErrorItem", DefaultHttpStatus = 400 },
                    new() { Code = "Common.InvalidInputType", Location = "validationErrorItem", DefaultHttpStatus = 400 },
                    new() { Code = "Common.InvalidInput", Location = "validationErrorItem", DefaultHttpStatus = 400 }
                ]
            },
            ["common-model-binding-query"] = new()
            {
                Name = "common-model-binding-query",
                Description = "ASP.NET Core Model Binding failures for actions accepting query parameters.",
                HttpStatus = 400,
                Codes =
                [
                    new() { Code = "Common.ValidationFailed", Location = "errorCode", DefaultHttpStatus = 400 },
                    new() { Code = "Common.InvalidInputType", Location = "validationErrorItem", DefaultHttpStatus = 400 },
                    new() { Code = "Common.InvalidInput", Location = "validationErrorItem", DefaultHttpStatus = 400 }
                ]
            },
            ["common-validation-behaviour"] = new()
            {
                Name = "common-validation-behaviour",
                Description = "MediatR pipeline FluentValidation failures.",
                HttpStatus = 400,
                Codes =
                [
                    new() { Code = "Common.ValidationFailed", Location = "errorCode", DefaultHttpStatus = 400 },
                    new() { Code = "Common.Validation", Location = "validationErrorItem", DefaultHttpStatus = 400 }
                ]
            },
            ["common-auth-challenge"] = new()
            {
                Name = "common-auth-challenge",
                Description = "Authentication challenge failures for protected endpoints.",
                HttpStatus = 401,
                Codes =
                [
                    new() { Code = "Auth.Unauthorized", Location = "errorCode", DefaultHttpStatus = 401 }
                ]
            },
            ["common-authz-forbid"] = new()
            {
                Name = "common-authz-forbid",
                Description = "Authorization forbid failures for role or policy protected endpoints.",
                HttpStatus = 403,
                Codes =
                [
                    new() { Code = "Auth.Forbidden", Location = "errorCode", DefaultHttpStatus = 403 }
                ]
            },
            ["common-rate-limiting"] = new()
            {
                Name = "common-rate-limiting",
                Description = "Rate limit rejection when client IP exceeds permitted request threshold.",
                HttpStatus = 429,
                Codes =
                [
                    new() { Code = "Common.TooManyRequests", Location = "errorCode", DefaultHttpStatus = 429 }
                ]
            },
            ["common-uow-concurrency"] = new()
            {
                Name = "common-uow-concurrency",
                Description = "Optimistic concurrency conflict on commands mutating entities with RowVersion or token rotation.",
                HttpStatus = 409,
                Codes =
                [
                    new() { Code = "Common.ConcurrencyConflict", Location = "errorCode", DefaultHttpStatus = 409 }
                ]
            },
            ["common-uow-unique-constraint"] = new()
            {
                Name = "common-uow-unique-constraint",
                Description = "Unique index constraint violation on commands inserting unique fields (e.g. Email).",
                HttpStatus = 409,
                Codes =
                [
                    new() { Code = "Common.UniqueConstraintViolation", Location = "errorCode", DefaultHttpStatus = 409 }
                ]
            },
            ["common-content-negotiation"] = new()
            {
                Name = "common-content-negotiation",
                Description = "HTTP 415 Unsupported Media Type for actions accepting a request body.",
                HttpStatus = 415,
                Codes =
                [
                    new() { Code = "Common.UnsupportedMediaType", Location = "errorCode", DefaultHttpStatus = 415 }
                ]
            },
            ["global-unmatched-routing"] = new()
            {
                Name = "global-unmatched-routing",
                Description = "Framework routing errors for unmatched routes or HTTP methods.",
                HttpStatus = null,
                Codes =
                [
                    new() { Code = "Common.EndpointNotFound", Location = "errorCode", DefaultHttpStatus = 404 },
                    new() { Code = "Common.MethodNotAllowed", Location = "errorCode", DefaultHttpStatus = 405 }
                ]
            },
            ["global-unhandled-exception"] = new()
            {
                Name = "global-unhandled-exception",
                Description = "Unhandled 500 server error caught by GlobalExceptionHandler.",
                HttpStatus = 500,
                Codes =
                [
                    new() { Code = "Common.UnexpectedError", Location = "errorCode", DefaultHttpStatus = 500 }
                ]
            }
        };
    }
}
