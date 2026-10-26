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
        if (document.Components?.Schemas != null &&
            document.Components.Schemas.TryGetValue("ProblemDetails", out var problemDetailsSchema) &&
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

            // Only present on 409 Plant.OpenTasksNotConfirmed (UC-039).
            pdSchema.Properties["openTasks"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["id"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                        ["taskType"] = new OpenApiSchema { Type = JsonSchemaType.String },
                        ["status"] = new OpenApiSchema { Type = JsonSchemaType.String },
                        ["executionDate"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date" }
                    }
                }
            };
        }

        if (document.Paths != null)
        {
            var problemDetailsRef = new OpenApiSchemaReference("ProblemDetails", document);

            foreach (var (_, pathItem) in document.Paths)
            {
                if (pathItem.Operations == null)
                {
                    continue;
                }

                foreach (var (_, operation) in pathItem.Operations)
                {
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
}
