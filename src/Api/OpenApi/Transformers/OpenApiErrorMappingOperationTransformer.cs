using System.Globalization;
using System.Text;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HQSCare.Api.OpenApi;

public sealed class OpenApiErrorMappingOperationTransformer : IOpenApiOperationTransformer
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (context.Description.ActionDescriptor is ControllerActionDescriptor cad)
        {
            ApplyMappingCore(operation, cad, context.Document);
        }

        return Task.CompletedTask;
    }

    public static void ApplyMappingCore(
        OpenApiOperation operation,
        ControllerActionDescriptor cad,
        OpenApiDocument? document = null,
        OperationMappingDefinition? explicitMapping = null)
    {
        var controllerType = cad.ControllerTypeInfo.AsType();
        var actionMethodName = cad.MethodInfo.Name;

        var mapping = explicitMapping ?? OpenApiErrorMappingRegistry.Instance.FindMapping(controllerType, actionMethodName);
        if (typeof(ApiControllerBase).IsAssignableFrom(controllerType))
        {
            if (mapping == null)
            {
                throw new InvalidOperationException(
                    $"Missing error mapping for action '{controllerType.Name}.{actionMethodName}'. All API actions must be registered in OpenApiErrorMappingRegistry.");
            }

            var computedOpId = $"{cad.ControllerName}_{cad.ActionName}";
            if (!string.Equals(computedOpId, mapping.ExpectedOperationId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"OperationId mismatch for action '{controllerType.Name}.{actionMethodName}'. Registry expected '{mapping.ExpectedOperationId}', but action descriptor computed '{computedOpId}'.");
            }

            if (string.IsNullOrEmpty(operation.OperationId))
            {
                throw new InvalidOperationException(
                    $"Missing OperationId for action '{controllerType.Name}.{actionMethodName}'. Operation must have a non-empty OperationId matching expected '{mapping.ExpectedOperationId}'.");
            }

            if (!string.Equals(operation.OperationId, mapping.ExpectedOperationId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"OperationId mismatch for action '{controllerType.Name}.{actionMethodName}'. Expected '{mapping.ExpectedOperationId}', but operation.OperationId was '{operation.OperationId}'.");
            }
        }
        else if (mapping == null)
        {
            return;
        }

        var allProfiles = OpenApiCommonProfiles.GetProfiles();
        var allCatalogCodes = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        // Detect if action accepts a request body
        var hasRequestBody = operation.RequestBody != null ||
            (cad.Parameters != null && cad.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Body));

        operation.Responses ??= new OpenApiResponses();

        // Ensure all expected status codes exist in operation.Responses (synthesizing with ProblemDetails schema)
        var allExpectedStatuses = mapping.ExplicitErrors
            .Select(e => e.StatusCode)
            .Concat(mapping.AppliedProfiles
                .Where(allProfiles.ContainsKey)
                .Select(p => allProfiles[p].HttpStatus)
                .Where(s => s.HasValue)
                .Select(s => s!.Value))
            .Distinct();

        foreach (var sc in allExpectedStatuses)
        {
            var key = sc.ToString(CultureInfo.InvariantCulture);
            if (!operation.Responses.ContainsKey(key))
            {
                operation.Responses[key] = new OpenApiResponse
                {
                    Description = GetDefaultStatusDescription(sc),
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        [ProblemDetailsDefaults.ProblemJsonMediaType] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchemaReference("ProblemDetails", document)
                        }
                    }
                };
            }
        }

        // Synthesize 415 response if action has request body and 415 is not already declared
        if (hasRequestBody && !operation.Responses.ContainsKey("415"))
        {
            operation.Responses["415"] = new OpenApiResponse
            {
                Description = "Unsupported Media Type.",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    [ProblemDetailsDefaults.ProblemJsonMediaType] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchemaReference("ProblemDetails", document)
                    }
                }
            };
        }

        // Process all 4xx and 5xx responses
        var statusKeys = operation.Responses.Keys.ToList();
        foreach (var statusKey in statusKeys)
        {
            if (!int.TryParse(statusKey, out var statusCode) || statusCode < 400)
            {
                continue;
            }

            if (!operation.Responses.TryGetValue(statusKey, out var responseBase) || responseBase is not OpenApiResponse response)
            {
                continue;
            }

            // Key by (Code, Location) to preserve Full Effective Set as pairs
            var candidateCodes = new Dictionary<(string Code, string Location), OperationErrorCodeItem>();
            var appliedProfilesForStatus = new HashSet<string>(StringComparer.Ordinal);

            // 1. Collect from applied profiles
            foreach (var profileName in mapping.AppliedProfiles)
            {
                if (!allProfiles.TryGetValue(profileName, out var profile))
                {
                    continue;
                }

                var profileMatchesStatus = profile.HttpStatus == statusCode;
                var hasMatchingCodes = false;

                foreach (var codeRef in profile.Codes)
                {
                    if (profileMatchesStatus || codeRef.DefaultHttpStatus == statusCode)
                    {
                        hasMatchingCodes = true;
                        var catalogEntry = allCatalogCodes.GetValueOrDefault(codeRef.Code);
                        var key = (codeRef.Code, codeRef.Location);
                        candidateCodes[key] = new OperationErrorCodeItem
                        {
                            Code = codeRef.Code,
                            Location = codeRef.Location,
                            Source = "profile",
                            Conditions = catalogEntry?.Conditions ?? string.Empty
                        };
                    }
                }

                if (profileMatchesStatus || hasMatchingCodes)
                {
                    appliedProfilesForStatus.Add(profileName);
                }
            }

            // 2. Collect from explicit operation errors (overriding profile entries on the exact (Code, Location) pair)
            foreach (var explicitError in mapping.ExplicitErrors)
            {
                if (explicitError.StatusCode == statusCode)
                {
                    var catalogEntry = allCatalogCodes.GetValueOrDefault(explicitError.Code);
                    var location = OpenApiErrorCatalogDiscovery.FormatLocation(explicitError.Location);
                    var key = (explicitError.Code, location);
                    var conditions = !string.IsNullOrEmpty(explicitError.Conditions)
                        ? explicitError.Conditions
                        : catalogEntry?.Conditions ?? string.Empty;

                    candidateCodes[key] = new OperationErrorCodeItem
                    {
                        Code = explicitError.Code,
                        Location = location,
                        Source = "operation",
                        Conditions = conditions
                    };
                }
            }

            var effectiveCodes = candidateCodes.Values
                .OrderBy(c => c.Code, StringComparer.Ordinal)
                .ThenBy(c => c.Location, StringComparer.Ordinal)
                .ToList();

            if (effectiveCodes.Count > 0)
            {
                response.Extensions ??= new Dictionary<string, IOpenApiExtension>();

                var codesJson = JsonSerializer.SerializeToNode(effectiveCodes, _serializerOptions);
                if (codesJson != null)
                {
                    response.Extensions["x-error-codes"] = new JsonNodeExtension(codesJson);
                }

                var profilesJson = JsonSerializer.SerializeToNode(appliedProfilesForStatus.OrderBy(p => p, StringComparer.Ordinal), _serializerOptions);
                if (profilesJson != null)
                {
                    response.Extensions["x-applied-profiles"] = new JsonNodeExtension(profilesJson);
                }

                // Render Markdown description with deterministic newline ('\n') across operating systems
                var sb = new StringBuilder();
                sb.Append(GetDefaultStatusDescription(statusCode)).Append('\n');
                sb.Append('\n');
                sb.Append("**Possible Error Codes:**").Append('\n');
                foreach (var item in effectiveCodes)
                {
                    var meta = allCatalogCodes.GetValueOrDefault(item.Code);
                    var desc = !string.IsNullOrEmpty(meta?.Description) ? meta.Description : item.Code;
                    var cond = !string.IsNullOrEmpty(item.Conditions) ? item.Conditions : meta?.Conditions;

                    sb.Append(CultureInfo.InvariantCulture, $"- `{item.Code}` (location: `{item.Location}`): {desc}");
                    if (!string.IsNullOrEmpty(cond))
                    {
                        sb.Append(CultureInfo.InvariantCulture, $" Conditions: {cond}");
                    }
                    sb.Append('\n');
                }

                response.Description = sb.ToString().TrimEnd();
            }
        }
    }

    private static string GetDefaultStatusDescription(int statusCode) => statusCode switch
    {
        400 => "Bad Request. Request validation or model binding failed.",
        401 => "Unauthorized. Authentication failed or credentials missing.",
        403 => "Forbidden. Insufficient permissions or account locked.",
        404 => "Not Found. The requested resource does not exist.",
        405 => "Method Not Allowed. The HTTP method is not supported for this endpoint.",
        409 => "Conflict. State conflict or unique constraint violation.",
        415 => "Unsupported Media Type. Request body content type not supported.",
        429 => "Too Many Requests. Rate limit exceeded.",
        500 => "Internal Server Error. An unexpected error occurred.",
        503 => "Service Unavailable. A required downstream channel could not complete the request; nothing was changed.",
        _ => $"Error response with HTTP status {statusCode}."
    };
}
