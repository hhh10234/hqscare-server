using System.Text.Json.Nodes;
using HQSCare.Api.Errors;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HQSCare.Api.OpenApi;

internal sealed class OpenApiContractDocumentTransformer : IOpenApiDocumentTransformer
{
    private static readonly string[] PhotoResponseMediaTypes = ["image/jpeg", "image/png", "image/webp"];

    private static readonly HashSet<string> HistoryRowVersionHeaderOperationIds = new(StringComparer.Ordinal)
    {
        "WorkerPortal_GetCompletionHistory",
        "WorkerPortal_GetCurrentCompletion",
        "WorkerPortal_GetCurrentCompletionPhotos",
        "WorkerPortal_GetCurrentCompletionTextChunks",
        "WorkerPortal_GetHistoryCompletionPhotos",
        "WorkerPortal_GetHistoryCompletionTextChunks"
    };

    private static readonly HashSet<string> TaskRowVersionHeaderOperationIds = new(StringComparer.Ordinal)
    {
        "CareTasks_GetWorkerRejoinRequests",
        "WorkerPortal_GetTaskDetail",
        "WorkerPortal_CreateProgressUpdate",
        "WorkerPortal_CompleteTask"
    };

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

            SetRequiredProperties(document.Components.Schemas, "CreateRoutineCareTaskRequest",
                "targetScope", "executionDate", "executionMethod", "cropSeasonId", "cropSeasonStageId");

            SetRequiredProperties(document.Components.Schemas, "ScheduleCareTaskRequest",
                "rowVersion", "executionDate", "targetScope", "executionMethod");

            if (document.Components.Schemas.TryGetValue("ScheduleCareTaskRequest", out var scheduleRequest) &&
                scheduleRequest is OpenApiSchema scheduleSchema &&
                scheduleSchema.Properties?.TryGetValue("rowVersion", out var rowVersion) == true &&
                rowVersion is OpenApiSchema rowVersionSchema)
            {
                rowVersionSchema.Type = JsonSchemaType.String;
                rowVersionSchema.Format = "byte";
                rowVersionSchema.Description = "Base64-encoded 8-byte care task concurrency token.";
            }

            // Nullable response properties already have a local null branch. The shared
            // references must stay non-null for scheduled requests and executed tasks.
            RemoveNullEnumMember(document.Components.Schemas, "CareTaskTargetScope");
            RemoveNullEnumMember(document.Components.Schemas, "CareTaskExecutionMethod");

            SetRequiredProperties(document.Components.Schemas, "UpdateCareTaskDetailsRequest",
                "executionMethod", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "UpdateCareTaskNotesRequest",
                "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "RescheduleCareTaskRequest",
                "newExecutionDate", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "CancelCareTaskRequest",
                "cancellationReason", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "PlannedResourceInput",
                "inventoryItemId", "plannedQuantity");
            SetRequiredProperties(document.Components.Schemas, "CreateCampaignInput", "registrationStartDate");

            SetRequiredProperties(document.Components.Schemas, "AdjustCarePlanRequest",
                "careActionId", "adjustedRule", "reason", "effectiveDate", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "StartCareTaskRequest",
                "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "CompleteCareTaskRequest",
                "photoAttachmentIds", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "RequestCareTaskReworkRequest",
                "reworkReason", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "VerifyCareTaskRequest",
                "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "ResourceVerificationItem",
                "inventoryItemId");

            SetRequiredProperties(document.Components.Schemas, "WorkerInvitationActionRequest",
                "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "BootstrapWorkerPortalRequest",
                "invitationToken");

            SetRequiredProperties(document.Components.Schemas, "JoinWorkerTaskRequest",
                "name", "phoneNumber");

            SetRequiredProperties(document.Components.Schemas, "ApproveWorkerRejoinRequest",
                "requestRowVersion", "taskRowVersion", "selectedWorkerId");

            SetRequiredProperties(document.Components.Schemas, "DenyWorkerRejoinRequest",
                "requestRowVersion", "taskRowVersion");

            SetRequiredProperties(document.Components.Schemas, "ReserveWorkerRejoinAdmissionRequest",
                "admissionReceiptId", "taskRowVersion");

            SetRequiredProperties(document.Components.Schemas, "CreateWorkerProgressUpdateRequest",
                "note", "issueFlag", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "CompleteWorkerTaskRequest",
                "photoAttachmentIds", "rowVersion");

            SetRequiredProperties(document.Components.Schemas, "AutoGenerateZoneLayoutRequest",
                "directionMode", "rowSizingMode", "positionSizingMode");

            if (document.Components.Schemas.TryGetValue("SubmitPhiEvidenceRequest", out var submitEvidenceSchema) &&
                submitEvidenceSchema is OpenApiSchema submitEvidence)
            {
                submitEvidence.Required = new HashSet<string> { "kind", "content" };
            }

            if (document.Components.Schemas.TryGetValue("PhiEvidenceInput", out var inputEvidenceSchema) &&
                inputEvidenceSchema is OpenApiSchema inputEvidence)
            {
                inputEvidence.Required = new HashSet<string> { "date", "sourceReference", "sourceContent", "reason" };
            }

            if (document.Components.Schemas.TryGetValue("AutoGenerateZoneLayoutRequest", out var autoGenSchemaBase) &&
                autoGenSchemaBase is OpenApiSchema autoGenSchema &&
                autoGenSchema.Properties != null &&
                autoGenSchema.Properties.TryGetValue("boundaryMarginMeters", out var marginSchemaBase) &&
                marginSchemaBase is OpenApiSchema marginSchema)
            {
                marginSchema.Default ??= JsonValue.Create(1.5);
            }

            if (document.Components.Schemas.TryGetValue("UpdateVarietyLifecycleRequest", out var lifecycleSchema) &&
                lifecycleSchema is OpenApiSchema lifecycleReqSchema)
            {
                lifecycleReqSchema.Required?.Remove("reason");
            }
        }

        if (document.Paths != null)
        {
            var problemDetailsRef = new OpenApiSchemaReference("ProblemDetails", document);

            if (document.Paths.TryGetValue("/api/crop-catalog/varieties", out var cropVarietiesPath) &&
                cropVarietiesPath.Operations?.TryGetValue(HttpMethod.Get, out var cropVarieties) == true &&
                cropVarieties.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(parameter =>
                    string.Equals(parameter.Name, "FruitTypeId", StringComparison.Ordinal)) is { } fruitTypeId)
            {
                fruitTypeId.Required = true;
            }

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

                    if (string.Equals(operation.OperationId, "CareTasks_UploadPhoto", StringComparison.Ordinal) ||
                        string.Equals(operation.OperationId, "WorkerPortal_UploadPhoto", StringComparison.Ordinal) ||
                        string.Equals(operation.OperationId, "Findings_UploadPhoto", StringComparison.Ordinal))
                    {
                        operation.RequestBody = new OpenApiRequestBody
                        {
                            Required = true,
                            Content = new Dictionary<string, OpenApiMediaType>
                            {
                                ["multipart/form-data"] = new OpenApiMediaType
                                {
                                    Schema = new OpenApiSchema
                                    {
                                        Type = JsonSchemaType.Object,
                                        Required = new HashSet<string> { "file" },
                                        Properties = new Dictionary<string, IOpenApiSchema>
                                        {
                                            ["file"] = new OpenApiSchema
                                            {
                                                Type = JsonSchemaType.String,
                                                Format = "binary"
                                            }
                                        }
                                    }
                                }
                            }
                        };

                        operation.Parameters ??= [];
                        if (!operation.Parameters.OfType<OpenApiParameter>().Any(p =>
                                string.Equals(p.Name, "Idempotency-Key", StringComparison.OrdinalIgnoreCase) &&
                                p.In == ParameterLocation.Header))
                        {
                            operation.Parameters.Add(new OpenApiParameter
                            {
                                Name = "Idempotency-Key",
                                In = ParameterLocation.Header,
                                Required = false,
                                Schema = new OpenApiSchema
                                {
                                    Type = JsonSchemaType.String,
                                    MaxLength = 64
                                }
                            });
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
                            string[]? fileMediaTypes = operation.OperationId switch
                            {
                                "InputCampaigns_ExportDemandSummary" => ["text/csv"],
                                "CoordinationDocuments_Download" => ["application/pdf", "image/png", "image/jpeg"],
                                _ => null
                            };
                            if (fileMediaTypes is not null)
                            {
                                var fileContent = response.Content ?? throw new InvalidOperationException("File response content metadata is required.");
                                fileContent.Clear();
                                foreach (var mediaType in fileMediaTypes)
                                {
                                    fileContent[mediaType] = new OpenApiMediaType
                                    {
                                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }
                                    };
                                }
                                continue;
                            }
                            if ((string.Equals(operation.OperationId, "CareTasks_GetPhoto", StringComparison.Ordinal) ||
                                 string.Equals(operation.OperationId, "WorkerPortal_GetPhoto", StringComparison.Ordinal) ||
                                 string.Equals(operation.OperationId, "Findings_GetPhoto", StringComparison.Ordinal)) &&
                                string.Equals(statusCode, "200", StringComparison.Ordinal))
                            {
                                if (response is OpenApiResponse concretePhotoResponse)
                                {
                                    concretePhotoResponse.Content ??= new Dictionary<string, OpenApiMediaType>();
                                    concretePhotoResponse.Content.Clear();
                                    foreach (var mediaType in PhotoResponseMediaTypes)
                                    {
                                        concretePhotoResponse.Content[mediaType] = new OpenApiMediaType
                                        {
                                            Schema = new OpenApiSchema
                                            {
                                                Type = JsonSchemaType.String,
                                                Format = "binary"
                                            }
                                        };
                                    }
                                }
                            }
                            else if (response.Content != null && response.Content.Count > 0)
                            {
                                if (response.Content.TryGetValue("application/json", out var jsonResponseMedia))
                                {
                                    response.Content.Clear();
                                    response.Content["application/json"] = jsonResponseMedia;
                                }
                            }

                            if (!string.IsNullOrEmpty(operation.OperationId) &&
                                HistoryRowVersionHeaderOperationIds.Contains(operation.OperationId) &&
                                response is OpenApiResponse concreteHistoryResponse)
                            {
                                AddRequiredByteHeader(
                                    concreteHistoryResponse,
                                    "X-History-RowVersion",
                                    "Base64-encoded 8-byte completion projection head concurrency token.");
                            }

                            if (!string.IsNullOrEmpty(operation.OperationId) &&
                                TaskRowVersionHeaderOperationIds.Contains(operation.OperationId) &&
                                response is OpenApiResponse concreteTaskResponse)
                            {
                                AddRequiredByteHeader(
                                    concreteTaskResponse,
                                    "X-Task-RowVersion",
                                    "Base64-encoded 8-byte care task concurrency token.");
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

    private static void AddRequiredByteHeader(
        OpenApiResponse response,
        string headerName,
        string description)
    {
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers[headerName] = new OpenApiHeader
        {
            Description = description,
            Required = true,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte"
            }
        };
    }

    private static void RemoveNullEnumMember(IDictionary<string, IOpenApiSchema> schemas, string name)
    {
        if (schemas.TryGetValue(name, out var schema) && schema is OpenApiSchema enumSchema)
        {
            enumSchema.Enum?.Remove(null!);
        }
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
