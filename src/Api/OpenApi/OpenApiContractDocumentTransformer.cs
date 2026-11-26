using HQSCare.Api.Errors;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HQSCare.Api.OpenApi;

internal sealed class OpenApiContractDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (document.Components?.Schemas != null)
        {
            if (document.Components.Schemas.TryGetValue("ProblemDetails", out var problemDetailsSchema) &&
                problemDetailsSchema is OpenApiSchema pdSchema)
            {
                pdSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

                pdSchema.Properties["errorCode"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String
                };

                pdSchema.Properties["traceId"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String
                };

                pdSchema.Properties["errors"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    AdditionalProperties = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Array,
                        Items = new OpenApiSchema
                        {
                            Type = JsonSchemaType.String
                        }
                    }
                };

                pdSchema.Properties["validationErrors"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    Items = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["field"] = new OpenApiSchema { Type = JsonSchemaType.String },
                            ["code"] = new OpenApiSchema { Type = JsonSchemaType.String },
                            ["message"] = new OpenApiSchema { Type = JsonSchemaType.String }
                        }
                    }
                };
            }

            SetRequiredProperties(document.Components.Schemas, "CreateRoutineCareTaskRequestDto",
                "targetScope", "executionDate", "executionMethod", "cropSeasonId", "cropSeasonStageId");

            SetRequiredProperties(document.Components.Schemas, "UpdateCareTaskDetailsRequestDto",
                "executionMethod", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "UpdateCareTaskNotesRequestDto",
                "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "RescheduleCareTaskRequestDto",
                "newExecutionDate", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "CancelCareTaskRequestDto",
                "cancellationReason", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "PlannedResourceInputDto",
                "inventoryItemId", "plannedQuantity");
        }

        if (document.Paths != null)
        {
            var problemDetailsRef = new OpenApiSchemaReference("ProblemDetails", document);

            if (document.Paths.TryGetValue("/api/contract-document-uploads", out var uploadPath) &&
                uploadPath.Operations is not null && uploadPath.Operations.TryGetValue(HttpMethod.Post, out var upload))
            {
                upload.RequestBody = new OpenApiRequestBody
                {
                    Required = true,
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["multipart/form-data"] = new()
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.Object,
                                Required = new HashSet<string> { "file", "purpose" },
                                Properties = new Dictionary<string, IOpenApiSchema>
                                {
                                    ["file"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                                    ["purpose"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Commercial or FinalDeliveryReceipt." },
                                    ["targetContractId"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid", Description = "Required for FinalDeliveryReceipt; absent for Commercial." }
                                },
                                AdditionalPropertiesAllowed = false
                            }
                        }
                    }
                };
            }

            foreach (var (_, pathItem) in document.Paths)
            {
                if (pathItem.Operations == null)
                {
                    continue;
                }

                foreach (var (_, operation) in pathItem.Operations)
                {
                    if (string.Equals(operation.OperationId, "CareTasks_GetPaged", StringComparison.Ordinal) ||
                        string.Equals(operation.OperationId, "CareTasks_GetById", StringComparison.Ordinal))
                    {
                        if (operation.Parameters != null)
                        {
                            foreach (var parameter in operation.Parameters)
                            {
                                if (parameter is OpenApiParameter p &&
                                    string.Equals(p.Name, "memberOrchardId", StringComparison.Ordinal))
                                {
                                    p.Required = true;
                                }
                            }
                        }
                    }

                    if (operation.RequestBody?.Content != null && operation.RequestBody.Content.Count > 0)
                    {
                        if (operation.RequestBody.Content.TryGetValue("application/json", out var jsonBodyMedia))
                        {
                            operation.RequestBody.Content.Clear();
                            operation.RequestBody.Content["application/json"] = jsonBodyMedia;
                        }
                    }

                    if (operation.Responses == null)
                    {
                        continue;
                    }

                    foreach (var (statusCode, response) in operation.Responses)
                    {
                        if (statusCode.StartsWith('2'))
                        {
                            if (response.Content != null && response.Content.Count > 0)
                            {
                                if (response.Content.TryGetValue("application/json", out var jsonResponseMedia))
                                {
                                    response.Content.Clear();
                                    response.Content["application/json"] = jsonResponseMedia;
                                }
                            }
                        }
                        else if (statusCode.StartsWith('4') || statusCode.StartsWith('5'))
                        {
                            if (response.Content != null)
                            {
                                response.Content.Clear();
                                response.Content[ProblemDetailsDefaults.ProblemJsonMediaType] = new OpenApiMediaType
                                {
                                    Schema = problemDetailsRef
                                };
                            }
                        }
                    }
                }
            }
        }

        return Task.CompletedTask;
    }

    private static void SetRequiredProperties(
        IDictionary<string, IOpenApiSchema> schemas,
        string schemaName,
        params string[] requiredProperties)
    {
        if (schemas.TryGetValue(schemaName, out var schema) &&
            schema is OpenApiSchema openApiSchema)
        {
            openApiSchema.Required ??= new HashSet<string>();
            foreach (var prop in requiredProperties)
            {
                openApiSchema.Required.Add(prop);
            }
        }
    }
}
