using System.Diagnostics;
using System.Text.Json;
using HQSCare.Api.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Api.Filters;

/// <summary>
/// Enforces WIRE-03 strict Worker Portal HTTP parsing and response hardening:
/// - Cache-Control: no-store and X-Content-Type-Options: nosniff on every response
/// - Strict query parameter allowlist rejecting unexpected query keys as WorkerPortal.UnknownField
/// - Body-less guard rejecting non-empty POST bodies as WorkerPortal.Body.NotAllowed
/// - 16 KiB raw UTF-8 body cap (413 ProblemDetails), MaxDepth 16, duplicate key rejection (WorkerPortal.DuplicateField),
///   and unknown body field rejection (WorkerPortal.UnknownField) without echoing sensitive input values.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
internal sealed class StrictWorkerPortalJsonAttribute : Attribute, IAsyncResourceFilter
{
    public const int MaxBodyBytes = 16 * 1024;
    public const int MaxJsonDepth = 16;

    public string[] AllowedBodyFields { get; init; } = [];

    public string[] AllowedQueryParams { get; init; } = [];

    public bool AllowBody { get; init; } = true;

    public bool DisallowNonEmptyBody { get; init; }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        ApplySecurityHeaders(httpContext.Response);

        var queryCheckResult = ValidateQueryParameters(httpContext);
        if (queryCheckResult is not null)
        {
            context.Result = queryCheckResult;
            return;
        }

        if (DisallowNonEmptyBody)
        {
            var bodyDisallowedResult = await ValidateEmptyBodyAsync(httpContext);
            if (bodyDisallowedResult is not null)
            {
                context.Result = bodyDisallowedResult;
                return;
            }
        }
        else if (AllowBody)
        {
            var bodyValidationResult = await ValidateJsonBodyAsync(httpContext);
            if (bodyValidationResult is not null)
            {
                context.Result = bodyValidationResult;
                return;
            }
        }

        await next();
        ApplySecurityHeaders(httpContext.Response);
    }

    private ObjectResult? ValidateQueryParameters(HttpContext httpContext)
    {
        if (httpContext.Request.Query.Count == 0)
        {
            return null;
        }

        var allowed = AllowedQueryParams.Length == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(AllowedQueryParams, StringComparer.OrdinalIgnoreCase);

        var unknownFields = httpContext.Request.Query.Keys
            .Where(k => !allowed.Contains(k))
            .ToArray();

        if (unknownFields.Length == 0)
        {
            return null;
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var field in unknownFields)
        {
            errors[field] = [WorkerPortalApiErrorCodes.UnknownField];
        }

        return CreateValidationProblem(
            httpContext,
            "One or more query parameters are not recognized.",
            errors);
    }

    private static async Task<ObjectResult?> ValidateEmptyBodyAsync(HttpContext httpContext)
    {
        var request = httpContext.Request;
        if (request.ContentLength is > 0)
        {
            return CreateValidationProblem(
                httpContext,
                "A request body is not allowed for this endpoint.",
                new Dictionary<string, string[]> { ["body"] = [WorkerPortalValidationCodes.BodyNotAllowed] });
        }

        request.EnableBuffering();
        var buffer = new byte[1];
        var read = await request.Body.ReadAsync(buffer.AsMemory(0, 1), httpContext.RequestAborted);
        request.Body.Position = 0;

        if (read > 0)
        {
            return CreateValidationProblem(
                httpContext,
                "A request body is not allowed for this endpoint.",
                new Dictionary<string, string[]> { ["body"] = [WorkerPortalValidationCodes.BodyNotAllowed] });
        }

        return null;
    }

    private async Task<ObjectResult?> ValidateJsonBodyAsync(HttpContext httpContext)
    {
        var request = httpContext.Request;
        if (request.ContentLength is > MaxBodyBytes)
        {
            return CreatePayloadTooLargeProblem(httpContext);
        }

        request.EnableBuffering();

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        var totalBytes = 0;

        while (true)
        {
            var remainingAllowed = MaxBodyBytes + 1 - totalBytes;
            var toRead = Math.Min(chunk.Length, remainingAllowed);
            var bytesRead = await request.Body.ReadAsync(chunk.AsMemory(0, toRead), httpContext.RequestAborted);
            if (bytesRead == 0)
            {
                break;
            }

            totalBytes += bytesRead;
            if (totalBytes > MaxBodyBytes)
            {
                request.Body.Position = 0;
                return CreatePayloadTooLargeProblem(httpContext);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, bytesRead), httpContext.RequestAborted);
        }

        request.Body.Position = 0;

        if (totalBytes == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(request.ContentType)
            && !request.ContentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rawBytes = buffer.GetBuffer().AsSpan(0, totalBytes);
        var allowedBody = AllowedBodyFields.Length == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(AllowedBodyFields, StringComparer.OrdinalIgnoreCase);

        try
        {
            var readerOptions = new JsonReaderOptions
            {
                MaxDepth = MaxJsonDepth,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            };

            var reader = new Utf8JsonReader(rawBytes, readerOptions);
            var objectKeysStack = new Stack<HashSet<string>>();
            var sawRootObject = false;

            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        if (sawRootObject && objectKeysStack.Count == 0)
                        {
                            return CreateInvalidJsonProblem(httpContext, "Multiple top-level JSON values are not permitted.");
                        }

                        if (!sawRootObject && objectKeysStack.Count == 0)
                        {
                            sawRootObject = true;
                        }

                        objectKeysStack.Push(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                        break;

                    case JsonTokenType.EndObject:
                        if (objectKeysStack.Count > 0)
                        {
                            objectKeysStack.Pop();
                        }

                        break;

                    case JsonTokenType.PropertyName:
                        var propName = reader.GetString() ?? string.Empty;
                        if (objectKeysStack.Count > 0)
                        {
                            var currentKeys = objectKeysStack.Peek();
                            if (!currentKeys.Add(propName))
                            {
                                return CreateValidationProblem(
                                    httpContext,
                                    "Duplicate JSON fields are not permitted.",
                                    new Dictionary<string, string[]>
                                    {
                                        [propName] = [WorkerPortalApiErrorCodes.DuplicateField],
                                    });
                            }

                            if (objectKeysStack.Count == 1 && AllowedBodyFields.Length > 0 && !allowedBody.Contains(propName))
                            {
                                return CreateValidationProblem(
                                    httpContext,
                                    "One or more JSON fields are not recognized.",
                                    new Dictionary<string, string[]>
                                    {
                                        [propName] = [WorkerPortalApiErrorCodes.UnknownField],
                                    });
                            }
                        }

                        break;

                    default:
                        if (!sawRootObject && objectKeysStack.Count == 0)
                        {
                            return CreateInvalidJsonProblem(httpContext, "Request payload must be a JSON object.");
                        }

                        break;
                }
            }

            if (!sawRootObject)
            {
                return CreateInvalidJsonProblem(httpContext, "Request payload must be a non-empty JSON object.");
            }
        }
        catch (JsonException)
        {
            return CreateInvalidJsonProblem(httpContext, "Malformed or unsupported JSON payload.");
        }

        return null;
    }

    private static void ApplySecurityHeaders(HttpResponse response)
    {
        if (!response.HasStarted)
        {
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
        }
    }

    private static ObjectResult CreateValidationProblem(
        HttpContext httpContext,
        string detail,
        IDictionary<string, string[]> errors)
    {
        var problem = new HttpValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation Failed",
            Detail = detail,
            Instance = httpContext.Request.Path.Value,
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions["errorCode"] = CommonValidationErrorCode;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" },
        };
    }

    private static ObjectResult CreatePayloadTooLargeProblem(HttpContext httpContext)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status413PayloadTooLarge,
            Title = "Payload Too Large",
            Detail = $"Request payload exceeds the maximum allowed size of {MaxBodyBytes} bytes.",
            Instance = httpContext.Request.Path.Value,
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions["errorCode"] = CommonInvalidInputErrorCode;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status413PayloadTooLarge,
            ContentTypes = { "application/problem+json" },
        };
    }

    private static ObjectResult CreateInvalidJsonProblem(HttpContext httpContext, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Invalid JSON Payload",
            Detail = detail,
            Instance = httpContext.Request.Path.Value,
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions["errorCode"] = "Common.InvalidJsonFormat";

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" },
        };
    }

    private const string CommonValidationErrorCode = "Common.ValidationFailed";
    private const string CommonInvalidInputErrorCode = "Common.InvalidInput";
}
