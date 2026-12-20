using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Api.OpenApi;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiErrorMappingIntegrityTests
{
    // FE-02 wave 1 adds Commitments_Reconfirm (AMENDMENT-v0.6 §2); wave 2 adds receipt, receipt correction,
    // receipt response and grade suggestions (AMENDMENT-v0.7); wave 3 adds the 7 OfferResponses operations (AMENDMENT-v0.8).
    private const int ExpectedMergedOperationCount = 236 + 4 + 9 + 11 + 5 + 5 + 1 + 2 + 2 + 2 + 1 + 2 + 1 + 4 + 7;
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly string[] _expectedContentNegotiationProfile = ["common-content-negotiation"];
    private static readonly string[] _expectedPhiEvidenceBodyOperations =
        ["PhiEvidence_Submit", "PhiEvidence_Correct", "PhiEvidence_Review"];

    private static readonly string[] _masterDataMutationKinds =
        ["missing-code", "wrong-status", "wrong-location", "missing-profile"];

    private static readonly IReadOnlyList<ControllerActionDescriptor> _discoveredActionDescriptors = DiscoverControllerActionDescriptors();

    private static List<ControllerActionDescriptor> DiscoverControllerActionDescriptors()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore()
            .AddApplicationPart(typeof(HQSCare.Api.AssemblyMarker).Assembly);

        using var sp = services.BuildServiceProvider();
        var provider = sp.GetRequiredService<IActionDescriptorCollectionProvider>();

        return provider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(cad => typeof(ApiControllerBase).IsAssignableFrom(cad.ControllerTypeInfo.AsType()))
            .ToList();
    }

    private static readonly Dictionary<string, ExpectedOperationSpec> _authoritativeExpectedErrorMatrix = new()
    {
        ["PhiEvidence_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PhiEvidenceController),
            ActionMethodName = nameof(PhiEvidenceController.GetListAsync),
            OperationId = "PhiEvidence_GetList",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-validation-behaviour", "common-model-binding-query"],
            StatusErrors = new()
            {
                [400] = [("Common.CropSeasonId.Invalid", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode")],
            }
        },
        ["PhiEvidence_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PhiEvidenceController),
            ActionMethodName = nameof(PhiEvidenceController.GetByIdAsync),
            OperationId = "PhiEvidence_GetById",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] = [("Common.CropSeasonId.Invalid", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("PhiEvidence.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode"), ("PhiEvidence.NotFound", "errorCode")],
            }
        },
        ["PhiEvidence_Submit"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PhiEvidenceController),
            ActionMethodName = nameof(PhiEvidenceController.SubmitAsync),
            OperationId = "PhiEvidence_Submit",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-validation-behaviour", "common-model-binding-body", "common-content-negotiation", "common-uow-concurrency", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] = [("Common.CropSeasonId.Invalid", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("PhiEvidence.Content.Invalid", "validationErrorItem"), ("PhiEvidence.InvalidContent", "both")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("Common.UniqueConstraintViolation", "errorCode"), ("PhiEvidence.ApplicationAlreadyRecorded", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        },
        ["PhiEvidence_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PhiEvidenceController),
            ActionMethodName = nameof(PhiEvidenceController.CorrectAsync),
            OperationId = "PhiEvidence_Correct",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-validation-behaviour", "common-model-binding-body", "common-content-negotiation", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] = [("Common.CropSeasonId.Invalid", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("PhiEvidence.Content.Invalid", "validationErrorItem"), ("PhiEvidence.Id.Required", "validationErrorItem"), ("PhiEvidence.InvalidContent", "both"), ("PhiEvidence.RowVersion.Invalid", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode"), ("PhiEvidence.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        },
        ["PhiEvidence_Review"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PhiEvidenceController),
            ActionMethodName = nameof(PhiEvidenceController.ReviewAsync),
            OperationId = "PhiEvidence_Review",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-validation-behaviour", "common-model-binding-body", "common-content-negotiation", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] = [("Common.CropSeasonId.Invalid", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("PhiEvidence.Content.Invalid", "validationErrorItem"), ("PhiEvidence.Id.Required", "validationErrorItem"), ("PhiEvidence.Review.Invalid", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("PhiEvidence.SelfReviewForbidden", "errorCode")],
                [404] = [("CropSeason.NotFound", "errorCode"), ("PhiEvidence.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        },
        ["InputCampaigns_ExportDemandSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.ExportDemandSummaryAsync),
            OperationId = "InputCampaigns_ExportDemandSummary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("InputCampaign.CampaignId.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("InputCampaign.NotFound", "errorCode")],
            }
        },
        ["CoordinationDocuments_Upload"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.UploadAsync),
            OperationId = "CoordinationDocuments_Upload",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.Content.OutOfRange", "validationErrorItem"), ("CoordinationDocument.FileName.InvalidFormat", "validationErrorItem"), ("CoordinationDocument.InvalidFile", "errorCode"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        },
        ["CoordinationDocuments_Download"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.DownloadAsync),
            OperationId = "CoordinationDocuments_Download",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.Id.Required", "validationErrorItem"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
            }
        },
        ["CoordinationDocuments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CoordinationDocumentsController),
            ActionMethodName = nameof(CoordinationDocumentsController.GetPagedAsync),
            OperationId = "CoordinationDocuments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.InvalidInput", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("Common.ValidationFailed", "errorCode"), ("CoordinationDocument.TargetId.Required", "validationErrorItem"), ("CoordinationDocument.TargetType.InvalidValue", "validationErrorItem"), ("CoordinationDocument.TargetType.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CoordinationDocument.NotFound", "errorCode")],
            }
        },
        ["FruitTypes_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetPagedAsync),
            OperationId = "FruitTypes_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("FruitType.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["FruitTypes_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetNameOptionsAsync),
            OperationId = "FruitTypes_GetNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("FruitType.Status.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["FruitTypes_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.CreateByNameAsync),
            OperationId = "FruitTypes_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("FruitType.NameAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["FruitTypes_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetByIdAsync),
            OperationId = "FruitTypes_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("FruitType.NotFound", "errorCode")
                ]
            }
        },
        ["FruitTypes_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.CreateAsync),
            OperationId = "FruitTypes_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("FruitType.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["FruitTypes_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.UpdateAsync),
            OperationId = "FruitTypes_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Id.Required", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem"),
                    ("FruitType.RowVersion.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("FruitType.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["FruitTypes_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.UpdateStatusAsync),
            OperationId = "FruitTypes_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Id.Required", "validationErrorItem"),
                    ("FruitType.IsActive.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("FruitType.AlreadyActive", "errorCode"),
                    ("FruitType.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Varieties_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetPagedAsync),
            OperationId = "Varieties_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Variety.Status.InvalidValue", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["Varieties_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetNameOptionsAsync),
            OperationId = "Varieties_GetNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Variety.Status.InvalidValue", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["Varieties_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.CreateByNameAsync),
            OperationId = "Varieties_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("FruitType.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("Variety.NameAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Varieties_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetByIdAsync),
            OperationId = "Varieties_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Variety.NotFound", "errorCode")
                ]
            }
        },
        ["Varieties_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.CreateAsync),
            OperationId = "Varieties_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Variety.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Varieties_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.UpdateAsync),
            OperationId = "Varieties_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.Id.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem"),
                    ("Variety.RowVersion.Required", "validationErrorItem"),
                    ("Variety.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Variety.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Varieties_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.UpdateStatusAsync),
            OperationId = "Varieties_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.Id.Required", "validationErrorItem"),
                    ("Variety.IsActive.Required", "validationErrorItem"),
                    ("Variety.RowVersion.Required", "validationErrorItem"),
                    ("Variety.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Variety.AlreadyActive", "errorCode"),
                    ("Variety.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InputCampaigns_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetPagedAsync),
            OperationId = "InputCampaigns_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["InputCampaigns_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetByIdAsync),
            OperationId = "InputCampaigns_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["InputCampaigns_GetItemsPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetItemsPagedAsync),
            OperationId = "InputCampaigns_GetItemsPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["InputDemands_GetMinePaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetMinePagedAsync),
            OperationId = "InputDemands_GetMinePaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
            }
        },
        ["InputDemands_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetPagedAsync),
            OperationId = "InputDemands_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["InputCampaigns_GetDemandSummaryPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.GetDemandSummaryPagedAsync),
            OperationId = "InputCampaigns_GetDemandSummaryPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["InputDemands_GetAllocationsPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.GetAllocationsPagedAsync),
            OperationId = "InputDemands_GetAllocationsPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["SupplierDeliveries_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetPagedAsync),
            OperationId = "SupplierDeliveries_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },
        ["SupplierDeliveries_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetByIdAsync),
            OperationId = "SupplierDeliveries_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("SupplierDelivery.NotFound", "errorCode")
                ],
            }
        },
        ["SupplierDeliveries_GetLinesPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetLinesPagedAsync),
            OperationId = "SupplierDeliveries_GetLinesPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("SupplierDelivery.NotFound", "errorCode")
                ],
            }
        },
        ["InputHandovers_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetPagedAsync),
            OperationId = "InputHandovers_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
            }
        },
        ["InputHandovers_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetByIdAsync),
            OperationId = "InputHandovers_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputHandover.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode")
                ],
            }
        },
        ["InputHandovers_GetLinesPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.GetLinesPagedAsync),
            OperationId = "InputHandovers_GetLinesPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverStatus.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Page.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.PageNumber.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PageSize.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputCampaign.Status.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.TargetOrchardId.Required", "validationErrorItem"),
                    ("InputHandover.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode")
                ],
            }
        },
        ["InputCampaigns_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.CreateAsync),
            OperationId = "InputCampaigns_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.CampaignName.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignName.TooLong", "validationErrorItem"),
                    ("InputCampaign.DeliveryWindowNote.TooLong", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.EstimatedUnitPrice.Required", "validationErrorItem"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.InputProductId.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Items.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Items.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Items.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Items.Required", "validationErrorItem"),
                    ("InputCampaign.Mode.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Notes.TooLong", "validationErrorItem"),
                    ("InputCampaign.OfferedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.RegistrationDeadline.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.Required", "validationErrorItem"),
                    ("InputCampaign.RegistrationStartDate.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.InvalidRegistrationPeriod", "errorCode"),
                    ("InputCampaign.SupplierArrangement.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierArrangement.TooLong", "validationErrorItem"),
                    ("InputCampaign.UnitId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputCampaigns_Publish"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.PublishAsync),
            OperationId = "InputCampaigns_Publish",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignAlreadyClosed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CannotPublishWithoutItemsOrValidDeadline", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputDemands_Register"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.RegisterAsync),
            OperationId = "InputDemands_Register",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.CampaignItemId.Required", "validationErrorItem"),
                    ("InputDemand.DemandAlreadySubmitted", "errorCode"),
                    ("InputDemand.QuantityMustBePositive", "errorCode"),
                    ("InputDemand.RequestExceedsOfferedQuantity", "errorCode"),
                    ("InputDemand.RequestedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.RequestedQuantity.Required", "validationErrorItem"),
                    ("InputDemand.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CampaignItem.NotFound", "errorCode"),
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputDemands_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.UpdateAsync),
            OperationId = "InputDemands_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.InvalidOfferedQuantity", "errorCode"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputDemand.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputDemand.Id.Required", "validationErrorItem"),
                    ("InputDemand.QuantityMustBePositive", "errorCode"),
                    ("InputDemand.Reason.Required", "validationErrorItem"),
                    ("InputDemand.Reason.TooLong", "validationErrorItem"),
                    ("InputDemand.RequestExceedsOfferedQuantity", "errorCode"),
                    ("InputDemand.RequestedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.RequestedQuantity.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("InputDemand.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputDemands_Withdraw"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.WithdrawAsync),
            OperationId = "InputDemands_Withdraw",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.RegistrationDeadlineExpired", "errorCode"),
                    ("InputCampaign.RegistrationNotStarted", "errorCode"),
                    ("InputDemand.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputDemand.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputDemand.Id.Required", "validationErrorItem"),
                    ("InputDemand.Reason.Required", "validationErrorItem"),
                    ("InputDemand.Reason.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("InputDemand.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputCampaigns_ConfirmPurchase"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputCampaignsController),
            ActionMethodName = nameof(InputCampaignsController.ConfirmPurchaseAsync),
            OperationId = "InputCampaigns_ConfirmPurchase",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("CampaignItem.AllocationExceedsPurchasedQuantity", "errorCode"),
                    ("CampaignItem.ContextResolutionFailed", "errorCode"),
                    ("CampaignItem.PurchasedQuantityAndPriceRequired", "errorCode"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignItemId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotOpen", "errorCode"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ContextResolutionFailed", "errorCode"),
                    ("InputCampaign.ExpectedDeliveryDate.Required", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Items.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Items.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Items.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Items.Required", "validationErrorItem"),
                    ("InputCampaign.PurchasedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.PurchasedQuantity.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierReference.Required", "validationErrorItem"),
                    ("InputCampaign.SupplierReference.TooLong", "validationErrorItem"),
                    ("InputCampaign.UnitPrice.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.UnitPrice.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputDemands_SetAllocations"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputDemandsController),
            ActionMethodName = nameof(InputDemandsController.SetAllocationsAsync),
            OperationId = "InputDemands_SetAllocations",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("CampaignItem.AllocationExceedsPurchasedQuantity", "errorCode"),
                    ("CampaignItem.ContextResolutionFailed", "errorCode"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Allocations.Duplicate", "validationErrorItem"),
                    ("InputCampaign.Allocations.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Allocations.OutOfRange", "validationErrorItem"),
                    ("InputCampaign.Allocations.Required", "validationErrorItem"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputCampaign.Reason.Required", "validationErrorItem"),
                    ("InputCampaign.Reason.TooLong", "validationErrorItem"),
                    ("InputDemand.AllocatedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputDemand.AllocatedQuantity.Required", "validationErrorItem"),
                    ("InputDemand.AllocationBelowHandedOverQuantity", "errorCode"),
                    ("InputDemand.DemandId.Required", "validationErrorItem"),
                    ("InputDemand.NegativeAllocatedQuantity", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["SupplierDeliveries_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.CreateAsync),
            OperationId = "SupplierDeliveries_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.DeliveryDate.Required", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("SupplierDelivery.CampaignItemId.Required", "validationErrorItem"),
                    ("SupplierDelivery.DeliveryReference.Required", "validationErrorItem"),
                    ("SupplierDelivery.DeliveryReference.TooLong", "validationErrorItem"),
                    ("SupplierDelivery.ExcessDeliveryNoteRequired", "errorCode"),
                    ("SupplierDelivery.ExcessReceiptConfirmationRequired", "errorCode"),
                    ("SupplierDelivery.InvalidPriorReceivedQuantity", "errorCode"),
                    ("SupplierDelivery.Lines.Duplicate", "validationErrorItem"),
                    ("SupplierDelivery.Lines.InvalidValue", "validationErrorItem"),
                    ("SupplierDelivery.Lines.OutOfRange", "validationErrorItem"),
                    ("SupplierDelivery.Lines.Required", "validationErrorItem"),
                    ("SupplierDelivery.Note.TooLong", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantity.OutOfRange", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantity.Required", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantityMustBePositive", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CampaignItem.NotFound", "errorCode"),
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputHandovers_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.CreateAsync),
            OperationId = "InputHandovers_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputCampaign.HandoverDate.Required", "validationErrorItem"),
                    ("InputCampaign.InactiveReference", "errorCode"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputHandover.CampaignItemId.Required", "validationErrorItem"),
                    ("InputHandover.HandoverCode.Required", "validationErrorItem"),
                    ("InputHandover.HandoverCode.TooLong", "validationErrorItem"),
                    ("InputHandover.HandoverExceedsAllocation", "errorCode"),
                    ("InputHandover.HandoverExceedsAvailableStock", "errorCode"),
                    ("InputHandover.HandoverQuantity.OutOfRange", "validationErrorItem"),
                    ("InputHandover.HandoverQuantity.Required", "validationErrorItem"),
                    ("InputHandover.InvalidHandoverStatus", "errorCode"),
                    ("InputHandover.Lines.Duplicate", "validationErrorItem"),
                    ("InputHandover.Lines.InvalidValue", "validationErrorItem"),
                    ("InputHandover.Lines.OutOfRange", "validationErrorItem"),
                    ("InputHandover.Lines.Required", "validationErrorItem"),
                    ("InputHandover.Notes.TooLong", "validationErrorItem"),
                    ("InputHandover.TargetOrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InputHandovers_Confirm"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputHandoversController),
            ActionMethodName = nameof(InputHandoversController.ConfirmAsync),
            OperationId = "InputHandovers_Confirm",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.InvalidRequest", "errorCode"),
                    ("InputHandover.DiscrepancyReason.TooLong", "validationErrorItem"),
                    ("InputHandover.DiscrepancyReasonRequired", "errorCode"),
                    ("InputHandover.ExpectedInventoryVersion.InvalidFormat", "validationErrorItem"),
                    ("InputHandover.ExpectedInventoryVersion.Required", "validationErrorItem"),
                    ("InputHandover.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputHandover.ExpectedVersion.Required", "validationErrorItem"),
                    ("InputHandover.HandoverLineId.Required", "validationErrorItem"),
                    ("InputHandover.Id.Required", "validationErrorItem"),
                    ("InputHandover.IncompatibleInventoryItem", "errorCode"),
                    ("InputHandover.InvalidHandoverStatus", "errorCode"),
                    ("InputHandover.InventoryItemId.Required", "validationErrorItem"),
                    ("InputHandover.Lines.Duplicate", "validationErrorItem"),
                    ("InputHandover.Lines.InvalidValue", "validationErrorItem"),
                    ("InputHandover.Lines.OutOfRange", "validationErrorItem"),
                    ("InputHandover.Lines.Required", "validationErrorItem"),
                    ("InputHandover.ReceiptOutOfRange", "errorCode"),
                    ("InputHandover.ReceivedQuantity.OutOfRange", "validationErrorItem"),
                    ("InputHandover.ReceivedQuantity.Required", "validationErrorItem"),
                    ("InputHandover.ReceivedQuantityRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputHandover.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputHandover.AlreadyConfirmed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["Units_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetPagedAsync),
            OperationId = "Units_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Unit.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["Units_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetByIdAsync),
            OperationId = "Units_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Unit.NotFound", "errorCode")
                ]
            }
        },
        ["Units_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.CreateAsync),
            OperationId = "Units_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Code.Required", "validationErrorItem"),
                    ("Unit.Code.TooLong", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Unit.CodeAlreadyExists", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Units_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetNameOptionsAsync),
            OperationId = "Units_GetNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Unit.Status.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["Units_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.CreateByNameAsync),
            OperationId = "Units_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Unit.CodeAlreadyExists", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Units_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.UpdateAsync),
            OperationId = "Units_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Id.Required", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem"),
                    ("Unit.RowVersion.Required", "validationErrorItem"),
                    ("Unit.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Units_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.UpdateStatusAsync),
            OperationId = "Units_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Id.Required", "validationErrorItem"),
                    ("Unit.IsActive.Required", "validationErrorItem"),
                    ("Unit.RowVersion.Required", "validationErrorItem"),
                    ("Unit.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Unit.AlreadyActive", "errorCode"),
                    ("Unit.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["MemberOrchards_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetPagedAsync),
            OperationId = "MemberOrchards_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("MemberOrchard.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["MemberOrchards_GetMemberOrchardById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetMemberOrchardByIdAsync),
            OperationId = "MemberOrchards_GetMemberOrchardById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["MemberOrchards_RegisterMemberOrchard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.RegisterMemberOrchardAsync),
            OperationId = "MemberOrchards_RegisterMemberOrchard",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.TargetOwnerId.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.TooLong", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.InvalidUnicode", "validationErrorItem"),
                    ("MemberOrchard.Address.Required", "validationErrorItem"),
                    ("MemberOrchard.Address.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ApproximateArea.OutOfRange", "validationErrorItem"),
                    ("MemberOrchard.ContactInformation.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("MemberOrchard.NameAlreadyExists", "errorCode"),
                    ("MemberOrchard.OwnerInactive", "errorCode"),
                    ("MemberOrchard.OwnerAlreadyAssigned", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["MemberOrchards_UpdateInformation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.UpdateInformationAsync),
            OperationId = "MemberOrchards_UpdateInformation",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.TooLong", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.InvalidUnicode", "validationErrorItem"),
                    ("MemberOrchard.Address.Required", "validationErrorItem"),
                    ("MemberOrchard.Address.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ApproximateArea.OutOfRange", "validationErrorItem"),
                    ("MemberOrchard.ContactInformation.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode"),
                    ("Orchard.BoundaryModificationForbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["MemberOrchards_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.UpdateStatusAsync),
            OperationId = "MemberOrchards_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.IsActive.Required", "validationErrorItem"),
                    ("MemberOrchard.Reason.Required", "validationErrorItem"),
                    ("MemberOrchard.Reason.TooLong", "validationErrorItem"),
                    ("MemberOrchard.ReasonRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.AlreadyActive", "errorCode"),
                    ("MemberOrchard.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Users_CreateOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.CreateOrchardOwnerAsync),
            OperationId = "Users_CreateOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Username.Required", "validationErrorItem"),
                    ("User.Username.TooShort", "validationErrorItem"),
                    ("User.Username.TooLong", "validationErrorItem"),
                    ("User.Username.InvalidFormat", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.Password.Required", "validationErrorItem"),
                    ("User.Password.TooShort", "validationErrorItem"),
                    ("User.Password.MissingUppercase", "validationErrorItem"),
                    ("User.Password.MissingLowercase", "validationErrorItem"),
                    ("User.Password.MissingDigit", "validationErrorItem"),
                    ("User.Password.MissingSpecialChar", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("User.UsernameAlreadyExists", "errorCode"),
                    ("User.EmailAlreadyExists", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Auth_Login"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.LoginAsync),
            OperationId = "Auth_Login",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Identifier.Required", "validationErrorItem"),
                    ("User.Identifier.TooShort", "validationErrorItem"),
                    ("User.Identifier.TooLong", "validationErrorItem"),
                    ("User.Identifier.InvalidFormat", "validationErrorItem"),
                    ("User.Password.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("User.InvalidCredentials", "errorCode")
                ],
                [403] =
                [
                    ("User.AccountLockedTemporarily", "errorCode"),
                    ("User.AccountLocked", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },
        ["Auth_RefreshToken"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.RefreshTokenAsync),
            OperationId = "Auth_RefreshToken",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.RefreshToken.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.InvalidRefreshToken", "errorCode"),
                    ("Auth.RefreshTokenReused", "errorCode")
                ],
                [403] =
                [
                    ("User.AccountLocked", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },
        ["Auth_Logout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.LogoutAsync),
            OperationId = "Auth_Logout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.RefreshToken.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Auth_RequestPasswordReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.RequestPasswordResetAsync),
            OperationId = "Auth_RequestPasswordReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },
        ["Auth_ConfirmAccessReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.ConfirmAccessResetAsync),
            OperationId = "Auth_ConfirmAccessReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Auth.AccessResetToken.Required", "validationErrorItem"),
                    ("Auth.AccessResetToken.InvalidFormat", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem"),
                    ("User.NewPassword.SameAsCurrent", "validationErrorItem"),
                    ("User.InvalidAccessResetToken", "both")
                ],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },
        ["Auth_ConfirmPasswordReset"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AuthController),
            ActionMethodName = nameof(AuthController.ConfirmPasswordResetAsync),
            OperationId = "Auth_ConfirmPasswordReset",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-rate-limiting", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("Auth.PasswordResetCode.Required", "validationErrorItem"),
                    ("Auth.PasswordResetCode.InvalidFormat", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.InvalidPasswordResetCode", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [429] =
                [
                    ("Common.TooManyRequests", "errorCode")
                ]
            }
        },
        ["Account_GetMyProfile"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.GetMyProfileAsync),
            OperationId = "Account_GetMyProfile",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge"],
            StatusErrors = new()
            {
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ]
            }
        },
        ["Account_UpdateProfile"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.UpdateProfileAsync),
            OperationId = "Account_UpdateProfile",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Account_RequestRecoveryEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.RequestRecoveryEmailChangeAsync),
            OperationId = "Account_RequestRecoveryEmailChange",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyExists", "errorCode"), ("User.EmailChangeCooldown", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },
        ["Account_ConfirmRecoveryEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ConfirmRecoveryEmailChangeAsync),
            OperationId = "Account_ConfirmRecoveryEmailChange",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem"),
                    ("User.Code.Required", "validationErrorItem"),
                    ("User.Code.InvalidFormat", "validationErrorItem"),
                    ("User.InvalidEmailChangeCode", "both")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("Common.UniqueConstraintViolation", "errorCode"), ("User.EmailAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },
        ["Account_RequestEmailVerification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.RequestEmailVerificationAsync),
            OperationId = "Account_RequestEmailVerification",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyVerified", "errorCode"), ("User.EmailVerificationCooldown", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },
        ["Account_ConfirmEmailVerification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ConfirmEmailVerificationAsync),
            OperationId = "Account_ConfirmEmailVerification",
            HasRequestBody = true,
            Profiles = ["common-rate-limiting", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem"),
                    ("User.Code.Required", "validationErrorItem"),
                    ("User.Code.InvalidFormat", "validationErrorItem"),
                    ("User.InvalidEmailVerificationCode", "both")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.EmailAlreadyVerified", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")]
            }
        },
        ["Account_ChangePassword"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AccountController),
            ActionMethodName = nameof(AccountController.ChangePasswordAsync),
            OperationId = "Account_ChangePassword",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.CurrentPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.Required", "validationErrorItem"),
                    ("User.NewPassword.TooShort", "validationErrorItem"),
                    ("User.NewPassword.MissingUppercase", "validationErrorItem"),
                    ("User.NewPassword.MissingLowercase", "validationErrorItem"),
                    ("User.NewPassword.MissingDigit", "validationErrorItem"),
                    ("User.NewPassword.MissingSpecialChar", "validationErrorItem"),
                    ("User.NewPassword.SameAsCurrent", "validationErrorItem"),
                    ("User.InvalidCurrentPassword", "both")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Users_GetOrchardOwnersPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetOrchardOwnersPagedAsync),
            OperationId = "Users_GetOrchardOwnersPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["Users_GetOrchardOwnerById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.GetOrchardOwnerByIdAsync),
            OperationId = "Users_GetOrchardOwnerById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ]
            }
        },
        ["Users_RequestOrchardOwnerEmailChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.RequestOrchardOwnerEmailChangeAsync),
            OperationId = "Users_RequestOrchardOwnerEmailChange",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.Email.Required", "validationErrorItem"),
                    ("User.Email.InvalidFormat", "validationErrorItem"),
                    ("User.Email.TooLong", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.AccountInactive", "errorCode"),
                    ("User.EmailUnchanged", "errorCode"),
                    ("User.EmailAlreadyExists", "errorCode"),
                    ("User.EmailChangeCooldown", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Users_ToggleOrchardOwnerStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.ToggleOrchardOwnerStatusAsync),
            OperationId = "Users_ToggleOrchardOwnerStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.IsActive.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode"),
                    ("User.CannotModifyNonOrchardOwner", "errorCode")
                ],
                [404] =
                [
                    ("User.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.StatusAlreadySet", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Users_UpdateOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.UpdateOrchardOwnerAsync),
            OperationId = "Users_UpdateOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.FullName.Required", "validationErrorItem"),
                    ("User.FullName.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.Required", "validationErrorItem"),
                    ("User.PhoneNumber.TooLong", "validationErrorItem"),
                    ("User.PhoneNumber.InvalidFormat", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("User.PhoneNumberAlreadyExists", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Users_ResetOrchardOwnerAccess"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.ResetOrchardOwnerAccessAsync),
            OperationId = "Users_ResetOrchardOwnerAccess",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.IdentityVerified.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem"),
                    ("User.RowVersion.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("User.AccountInactive", "errorCode"), ("User.ContactEmailNotVerified", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] = [("User.AccessResetDeliveryFailed", "errorCode")]
            }
        },
        ["Users_UnlockOrchardOwner"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UsersController),
            ActionMethodName = nameof(UsersController.UnlockOrchardOwnerAsync),
            OperationId = "Users_UnlockOrchardOwner",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("User.Id.Required", "validationErrorItem"),
                    ("User.Reason.Required", "validationErrorItem"),
                    ("User.Reason.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode"), ("User.CannotModifyNonOrchardOwner", "errorCode")],
                [404] = [("User.NotFound", "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("User.AccountNotLocked", "errorCode"),
                    ("User.AccountInactive", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["MemberOrchards_GetAvailable"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MemberOrchardsController),
            ActionMethodName = nameof(MemberOrchardsController.GetAvailableAsync),
            OperationId = "MemberOrchards_GetAvailable",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["Orchards_GetBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetBoundaryAsync),
            OperationId = "Orchards_GetBoundary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_ConfigureBoundary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.ConfigureBoundaryAsync),
            OperationId = "Orchards_ConfigureBoundary",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.Boundary.Required", "validationErrorItem"),
                    ("MemberOrchard.Boundary.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.Required", "validationErrorItem"),
                    ("MemberOrchard.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("MemberOrchard.ZonesOutsideCorrectedBoundary", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.BoundaryRequiresActiveOrchard", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_GetZones"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZonesAsync),
            OperationId = "Orchards_GetZones",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_GetZoneNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZoneNameOptionsAsync),
            OperationId = "Orchards_GetZoneNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_GetAllZones"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetAllZonesAsync),
            OperationId = "Orchards_GetAllZones",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.MapReadLimitExceeded", "errorCode")
                ]
            }
        },
        ["Orchards_GetZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetZoneAsync),
            OperationId = "Orchards_GetZone",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_CreateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.CreateZoneAsync),
            OperationId = "Orchards_CreateZone",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.InvalidUnicode", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.ZoneCodeAlreadyExists", "errorCode"),
                    ("Zone.ZoneCodeAllocationFailed", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Zone.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_UpdateZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.UpdateZoneAsync),
            OperationId = "Orchards_UpdateZone",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.InvalidUnicode", "validationErrorItem"),
                    ("Zone.ZonePolygon.Required", "validationErrorItem"),
                    ("Zone.ZonePolygon.InvalidFormat", "validationErrorItem"),
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem"),
                    ("Zone.NotWithinOrchardBoundary", "errorCode"),
                    ("Zone.DoesNotContainAllPlantingRows", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.OrchardBoundaryRequired", "errorCode"),
                    ("Zone.OverlapsWithExistingZone", "errorCode"),
                    ("Zone.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Orchards_DeleteZone"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.DeleteZoneAsync),
            OperationId = "Orchards_DeleteZone",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Zone.RowVersion.Required", "validationErrorItem"),
                    ("Zone.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.OrchardId.Required", "validationErrorItem"),
                    ("Zone.ZoneId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Zone.CannotDeleteWithRows", "errorCode"),
                    ("Zone.CannotDeleteWithHistory", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["Orchards_GetSpatialSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetSpatialSummaryAsync),
            OperationId = "Orchards_GetSpatialSummary",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.FruitType.Unsupported", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("FruitType.NotFound", "errorCode")
                ]
            }
        },
        ["Plants_ChangeStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ChangeStatusAsync),
            OperationId = "Plants_ChangeStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.Id.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.NewStatus.Required", "validationErrorItem"),
                    ("Plant.NewStatus.InvalidValue", "validationErrorItem"),
                    ("Plant.EffectiveDate.Required", "validationErrorItem"),
                    ("Plant.Reason.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.StatusEffectiveDateInFuture", "both")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Plant.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Plant.CannotChangeTerminalPlant", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Plants_Replace"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.ReplaceAsync),
            OperationId = "Plants_Replace",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.PlantPositionId.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.RowVersion.NotAllowed", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmedOpenTasksVersion.TooLong", "validationErrorItem"),
                    ("Plant.PlantingDateInFuture", "both"),
                    ("Plant.StatusReasonRequired", "both"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("PlantPosition.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Plant.NoPlantToReplace", "errorCode"),
                    ("Plant.CurrentPlantChanged", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("Plant.OpenTasksNotConfirmed", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Plants_UpdateInformation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.UpdateInformationAsync),
            OperationId = "Plants_UpdateInformation",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.Id.Required", "validationErrorItem"),
                    ("Plant.RowVersion.Required", "validationErrorItem"),
                    ("Plant.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.InFuture", "validationErrorItem"),
                    ("Plant.Notes.TooLong", "validationErrorItem"),
                    ("Plant.PlantingDateInFuture", "both"),
                    ("Plant.StatusEffectiveDateBeforePlantingDate", "both"),
                    ("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate", "both")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Plant.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Plant.CannotChangeTerminalPlant", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["OrchardMap_GetMap"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.GetMapAsync),
            OperationId = "OrchardMap_GetMap",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardMap.Layers.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.Required", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.Required", "validationErrorItem"),
                    ("OrchardMap.MinLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MinLatitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLongitude.OutOfRange", "validationErrorItem"),
                    ("OrchardMap.MaxLatitude.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },
        ["Notifications_GetNotifications"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(NotificationsController),
            ActionMethodName = nameof(NotificationsController.GetNotificationsAsync),
            OperationId = "Notifications_GetNotifications",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ]
            }
        },
        ["Notifications_OpenNotification"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(NotificationsController),
            ActionMethodName = nameof(NotificationsController.OpenNotificationAsync),
            OperationId = "Notifications_OpenNotification",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (NotificationValidationCodes.IdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [404] =
                [
                    (NotificationErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["Dashboards_GetOrchardOperationalDashboard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DashboardsController),
            ActionMethodName = nameof(DashboardsController.GetOrchardOperationalDashboardAsync),
            OperationId = "Dashboards_GetOrchardOperationalDashboard",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (DashboardErrors.OrchardNotFoundCode, "errorCode")
                ]
            }
        },
        ["Dashboards_GetOrchardOperationalIndicator"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DashboardsController),
            ActionMethodName = nameof(DashboardsController.GetOrchardOperationalIndicatorAsync),
            OperationId = "Dashboards_GetOrchardOperationalIndicator",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (DashboardValidationCodes.IndicatorInvalid, "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (DashboardErrors.OrchardNotFoundCode, "errorCode")
                ]
            }
        },
        ["Dashboards_GetCooperativeCoordinationDashboard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DashboardsController),
            ActionMethodName = nameof(DashboardsController.GetCooperativeCoordinationDashboardAsync),
            OperationId = "Dashboards_GetCooperativeCoordinationDashboard",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["Dashboards_GetCooperativeCoordinationIndicator"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DashboardsController),
            ActionMethodName = nameof(DashboardsController.GetCooperativeCoordinationIndicatorAsync),
            OperationId = "Dashboards_GetCooperativeCoordinationIndicator",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (DashboardValidationCodes.IndicatorInvalid, "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["Dashboards_GetRecordDetail"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DashboardsController),
            ActionMethodName = nameof(DashboardsController.GetRecordDetailAsync),
            OperationId = "Dashboards_GetRecordDetail",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (DashboardValidationCodes.RecordTypeInvalid, "validationErrorItem"),
                    (DashboardValidationCodes.RecordIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (DashboardErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_CompareCropSeasons"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.CompareCropSeasonsAsync),
            OperationId = "CropSeasons_CompareCropSeasons",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.ZoneIdRequired, "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.SeasonIdsRequired, "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.MinimumSeasonsRequired, "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.MaximumSeasonsExceeded, "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.DuplicateSeasonsNotAllowed, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (ZoneErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_GetSeasonProductionSummaryPreview"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetSeasonProductionSummaryPreviewAsync),
            OperationId = "CropSeasons_GetSeasonProductionSummaryPreview",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (SeasonProductionSummaryValidationCodes.CropSeasonIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (SeasonProductionSummaryErrors.AlreadyPublishedCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_PublishSeasonProductionSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.PublishSeasonProductionSummaryAsync),
            OperationId = "CropSeasons_PublishSeasonProductionSummary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (SeasonProductionSummaryValidationCodes.CropSeasonIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    (SeasonProductionSummaryErrors.AlreadyPublishedCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_GetPublishedSeasonProductionSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetPublishedSeasonProductionSummaryAsync),
            OperationId = "CropSeasons_GetPublishedSeasonProductionSummary",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (SeasonProductionSummaryValidationCodes.CropSeasonIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.CreateAsync),
            OperationId = "CropSeasons_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.MemberOrchardIdRequired, "validationErrorItem"),
                    (CropSeasonComparisonValidationCodes.ZoneIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.VarietyIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.CurrentLifecycleStageIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.BaselineLifecycleIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.InitialSeasonalStageIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.StartDateRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.SeasonNameRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.SeasonNameTooLong, "validationErrorItem"),
                    (CropSeasonErrors.NoActivePlantsInZone.Code, "errorCode"),
                    (CropSeasonErrors.InitialSeasonalStageMismatch.Code, "errorCode"),
                    (CropSeasonErrors.InvalidDates.Code, "errorCode"),
                    (CropSeasonErrors.CrossOrchardExpense.Code, "errorCode"),
                    (CropSeasonErrors.SeasonNameRequired.Code, "errorCode"),
                    (CropSeasonErrors.VarietyMismatch.Code, "errorCode"),
                    (CropSeasonErrors.LifecycleStageNotFound.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (ZoneErrors.NotFoundCode, "errorCode"),
                    (VarietyErrors.NotFoundCode, "errorCode"),
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    (CropSeasonErrors.ActiveSeasonAlreadyExists.Code, "errorCode"),
                    (CropSeasonErrors.ProtocolNotPublished.Code, "errorCode"),
                    (CropSeasonErrors.ProtocolScopeExcluded.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CropSeasons_ApplyCarePlan"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.ApplyCarePlanAsync),
            OperationId = "CropSeasons_ApplyCarePlan",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.IdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CropSeasonErrors.SeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.LifecycleStageNotFound.Code, "errorCode"),
                    (VarietyLifecycleErrors.SeasonalStagesRequired.Code, "errorCode"),
                    (CropSeasonErrors.InitialSeasonalStageMismatch.Code, "errorCode"),
                    (CropSeasonErrors.OneTimeExpectedDateRequired.Code, "errorCode"),
                    (CropSeasonErrors.InvalidDates.Code, "errorCode"),
                    (CropSeasonErrors.InvalidCareActionInOneTimeDates.Code, "errorCode"),
                    (CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    (CropSeasonErrors.CarePlanAlreadyApplied.Code, "errorCode"),
                    (CropSeasonErrors.ProtocolNotPublished.Code, "errorCode"),
                    (CropSeasonErrors.ProtocolScopeExcluded.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CropSeasons_AdjustCarePlan"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.AdjustCarePlanAsync),
            OperationId = "CropSeasons_AdjustCarePlan",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.IdRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.CareActionIdRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.AdjustedRuleRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.AdjustedRuleTooLong, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.ReasonRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.EffectiveDateRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive, "validationErrorItem"),
                    (CropSeasonValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CropSeasonErrors.SeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.LifecycleStageNotFound.Code, "errorCode"),
                    (CropSeasonErrors.InvalidDates.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentReasonRequired.Code, "errorCode"),
                    (CropSeasonErrors.InvalidAdjustmentPayload.Code, "errorCode"),
                    (CropSeasonErrors.TargetStageMismatch.Code, "errorCode"),
                    (CropSeasonErrors.OneTimeDateNotAllowedForRecurring.Code, "errorCode"),
                    (CropSeasonErrors.InvalidCycleIntervalDays.Code, "errorCode"),
                    (CropSeasonErrors.CycleIntervalNotAllowedForOneTime.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentAlreadyExistsForDate.Code, "errorCode"),
                    (CropSeasonErrors.AppliedTimestampRequired.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.NoCarePlanCode, "errorCode"),
                    (CropSeasonErrors.StageNotFound.Code, "errorCode"),
                    (CropSeasonErrors.CareActionNotFound.Code, "errorCode"),
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CropSeasonErrors.BackdatedAdjustmentConflict.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentChainBlocked.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentBacklogPending.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentOrderViolation.Code, "errorCode"),
                    (CropSeasonErrors.InvalidAdjustmentStatusTransition.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode"),
                    (CropSeasonErrors.PendingExceptionAlreadyExists.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CropSeasons_GetSeasonalCarePlan"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetSeasonalCarePlanAsync),
            OperationId = "CropSeasons_GetSeasonalCarePlan",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.IdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.NoCarePlanCode, "errorCode")
                ],
                [409] =
                [
                    (CropSeasonErrors.CarePlanReadLimitExceeded.Code, "errorCode")
                ]
            }
        },
        ["CropSeasons_GetCarePlanAdjustments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetCarePlanAdjustmentsAsync),
            OperationId = "CropSeasons_GetCarePlanAdjustments",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.IdRequired, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.LimitOutOfRange, "validationErrorItem"),
                    (AdjustCarePlanValidationCodes.CursorInvalidFormat, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.NoCarePlanCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetByIdAsync),
            OperationId = "CropSeasons_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CropSeasonErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["CropSeasons_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetPagedAsync),
            OperationId = "CropSeasons_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.MemberOrchardIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.ZoneIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.VarietyIdRequired, "validationErrorItem"),
                    (CropSeasonValidationCodes.StatusInvalidValue, "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["PlantingRows_GetRows"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetRowsAsync),
            OperationId = "PlantingRows_GetRows",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ]
            }
        },
        ["PlantingRows_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetNameOptionsAsync),
            OperationId = "PlantingRows_GetNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("Zone.NotFound", "errorCode")]
            }
        },
        ["PlantingRows_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CreateByNameAsync),
            OperationId = "PlantingRows_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("Zone.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("PlantingRow.NameAlreadyExists", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["PlantingRows_GetRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.GetRowAsync),
            OperationId = "PlantingRows_GetRow",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ]
            }
        },
        ["PlantingRows_CreateRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CreateRowAsync),
            OperationId = "PlantingRows_CreateRow",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation", "common-uow-unique-constraint"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["PlantingRows_UpdateRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.UpdateRowAsync),
            OperationId = "PlantingRows_UpdateRow",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.Required", "validationErrorItem"),
                    ("PlantingRow.RowLineGeometry.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.RowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("PlantingRow.InvalidGeometry", "errorCode"),
                    ("PlantingRow.NotWithinZonePolygon", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [500] =
                [
                    ("PlantingRow.DistanceCalculationFailed", "errorCode")
                ]
            }
        },
        ["PlantingRows_DeleteRow"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.DeleteRowAsync),
            OperationId = "PlantingRows_DeleteRow",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.RowId.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("PlantingRow.CannotDeleteWithPositions", "errorCode"),
                    ("PlantingRow.CannotDeleteWithHistory", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["PlantPositions_PreviewPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.PreviewPositionsAsync),
            OperationId = "PlantPositions_PreviewPositions",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.Mode.Invalid", "validationErrorItem"),
                    ("PlantPosition.Count.PositiveRequired", "validationErrorItem"),
                    ("PlantPosition.Count.OutOfRange", "validationErrorItem"),
                    ("PlantPosition.PositionCode.Overflow", "validationErrorItem"),
                    ("PlantPosition.Mode.AppendRequiresExistingPositions", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotRegenerateWithPlants", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("PlantPosition.RowLengthExhausted", "errorCode"),
                    ("PlantPosition.ReductionNotSupported", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["PlantPositions_ConfigurePositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.ConfigurePositionsAsync),
            OperationId = "PlantPositions_ConfigurePositions",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.Mode.Invalid", "validationErrorItem"),
                    ("PlantPosition.Count.PositiveRequired", "validationErrorItem"),
                    ("PlantPosition.Count.OutOfRange", "validationErrorItem"),
                    ("PlantPosition.PositionCode.Overflow", "validationErrorItem"),
                    ("PlantPosition.LayoutSnapshotToken.Required", "validationErrorItem"),
                    ("PlantPosition.LayoutSnapshotToken.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.Mode.AppendRequiresExistingPositions", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode"),
                    ("PlantPosition.AppendRequiresExistingPositions", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotRegenerateWithPlants", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("PlantPosition.LayoutStale", "errorCode"),
                    ("PlantPosition.RowLengthExhausted", "errorCode"),
                    ("PlantPosition.ReductionNotSupported", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["PlantPositions_CorrectPositionCoordinates"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.CorrectPositionCoordinatesAsync),
            OperationId = "PlantPositions_CorrectPositionCoordinates",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.PositionId.Required", "validationErrorItem"),
                    ("PlantPosition.Coordinates.Required", "validationErrorItem"),
                    ("PlantPosition.Coordinates.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.Coordinates.LongitudeOutOfRange", "validationErrorItem"),
                    ("PlantPosition.Coordinates.LatitudeOutOfRange", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("PlantPosition.NotWithinZonePolygon", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.ConcurrencyConflict", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["PlantPositions_GetPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.GetPositionsAsync),
            OperationId = "PlantPositions_GetPositions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode")
                ]
            }
        },
        ["Plants_RegisterPlants"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.RegisterPlantsAsync),
            OperationId = "Plants_RegisterPlants",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.OrchardId.Required", "validationErrorItem"),
                    ("Plant.Mode.Required", "validationErrorItem"),
                    ("Plant.PositionIds.Required", "validationErrorItem"),
                    ("Plant.PositionIds.Empty", "validationErrorItem"),
                    ("Plant.PositionIds.OutOfRange", "validationErrorItem"),
                    ("Plant.PositionIds.Duplicate", "validationErrorItem"),
                    ("Plant.PositionIds.InvalidElement", "validationErrorItem"),
                    ("Plant.PositionIds.NotAllowed", "validationErrorItem"),
                    ("Plant.ZoneId.Required", "validationErrorItem"),
                    ("Plant.ZoneId.NotAllowed", "validationErrorItem"),
                    ("Plant.RowId.Required", "validationErrorItem"),
                    ("Plant.RowId.NotAllowed", "validationErrorItem"),
                    ("Plant.VarietyId.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.Required", "validationErrorItem"),
                    ("Plant.PlantingDate.InFuture", "validationErrorItem"),
                    ("Plant.InitialStatus.InvalidValue", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.Required", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.MismatchWithPlantingDate", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.BeforePlantingDate", "validationErrorItem"),
                    ("Plant.StatusEffectiveDate.InFuture", "validationErrorItem"),
                    ("Plant.StatusReason.Required", "validationErrorItem"),
                    ("Plant.StatusReason.NotAllowed", "validationErrorItem"),
                    ("Plant.Reason.TooLong", "validationErrorItem"),
                    ("Plant.Notes.TooLong", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.Required", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.Invalid", "validationErrorItem"),
                    ("Plant.ConfirmationSnapshotToken.NotAllowed", "validationErrorItem"),
                    ("Plant.Confirmation.NotAllowedForEmptyMode", "validationErrorItem"),
                    ("Plant.BatchSizeExceeded", "errorCode"),
                    ("Plant.RowHasNoPositions", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Variety.Inactive", "errorCode"),
                    ("Plant.PositionRequiresReplacement", "errorCode"),
                    ("Plant.AllPositionsOccupied", "errorCode"),
                    ("Plant.OccupiedPositionsConfirmationRequired", "errorCode"),
                    ("Plant.StaleConfirmationSnapshot", "errorCode"),
                    ("Plant.ActivePlantAlreadyExistsAtPosition", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["OrchardMap_Search"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardMapController),
            ActionMethodName = nameof(OrchardMapController.SearchAsync),
            OperationId = "OrchardMap_Search",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardMap.SearchTerm.Required", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("OrchardMap.LifecycleStatuses.InvalidValue", "validationErrorItem"),
                    ("OrchardMap.ObjectTypes.InvalidValue", "validationErrorItem"),
                    ("Common.FruitType.Unsupported", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFoundForOwner", "errorCode")
                ]
            }
        },
        ["Plants_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetByIdAsync),
            OperationId = "Plants_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("Plant.NotFound", "errorCode")
                ]
            }
        },
        ["Plants_GetPositionHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantsController),
            ActionMethodName = nameof(PlantsController.GetPositionHistoryAsync),
            OperationId = "Plants_GetPositionHistory",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Plant.PlantPositionId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("PlantPosition.NotFound", "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.CreateAsync),
            OperationId = "VarietyLifecycles_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VarietyIdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.EffectiveDateRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolCodeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolCodeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardCodeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardCodeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardVersionRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardVersionTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.TechnicalReferenceTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ScopeTypeInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DesignatedOrchardsRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverCredentialRefRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ChangeSummaryTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageDescriptionTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VietGapClauseRefTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.TransitionCriteriaTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurrenceInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurringRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.OneTimeRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.EnforcementLevelInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecommendedDosageTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleErrors.ProhibitedInputProductCode, "errorCode"),
                    (VarietyLifecycleErrors.ApproverCredentialsRequiredCode, "errorCode"),
                    (VarietyLifecycleErrors.DesignatedOrchardsRequiredCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidExpectedDurationDaysCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidToleranceDaysCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (VarietyErrors.NotFoundCode, "errorCode"),
                    (InputProductErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CommonErrors.ConcurrencyConflict.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.UpdateAsync),
            OperationId = "VarietyLifecycles_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.EffectiveDateRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ProtocolNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardCodeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardCodeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardVersionRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StandardVersionTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.TechnicalReferenceTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ScopeTypeInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DesignatedOrchardsRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverCredentialRefRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ChangeSummaryTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageDescriptionTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VietGapClauseRefTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.TransitionCriteriaTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurrenceInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurringRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.OneTimeRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.EnforcementLevelInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecommendedDosageTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid, "validationErrorItem"),
                    (VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode, "errorCode"),
                    (VarietyLifecycleErrors.ProhibitedInputProductCode, "errorCode"),
                    (VarietyLifecycleErrors.ApproverCredentialsRequiredCode, "errorCode"),
                    (VarietyLifecycleErrors.ChangeSummaryRequiredCode, "errorCode"),
                    (VarietyLifecycleErrors.DesignatedOrchardsRequiredCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidExpectedDurationDaysCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidToleranceDaysCode, "errorCode"),
                    (VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode"),
                    (InputProductErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetByIdAsync),
            OperationId = "VarietyLifecycles_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_GetCurrentByVariety"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetCurrentByVarietyAsync),
            OperationId = "VarietyLifecycles_GetCurrentByVariety",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.VarietyIdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetPagedAsync),
            OperationId = "VarietyLifecycles_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_GetVersions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetVersionsAsync),
            OperationId = "VarietyLifecycles_GetVersions",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["InventoryItems_CreateLocalMaterial"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateLocalMaterialAsync),
            OperationId = "InventoryItems_CreateLocalMaterial",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.Required", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.Positive", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.PrecisionInvalid", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_CreateLocalTool"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateLocalToolAsync),
            OperationId = "InventoryItems_CreateLocalTool",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InputProducts_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.GetPagedAsync),
            OperationId = "InputProducts_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },
        ["InputProducts_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.GetByIdAsync),
            OperationId = "InputProducts_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ]
            }
        },
        ["InputProducts_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.CreateAsync),
            OperationId = "InputProducts_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.ProductName.Required", "validationErrorItem"),
                    ("InputProduct.ProductName.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.Required", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.Required", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InputProduct.Brand.TooLong", "validationErrorItem"),
                    ("InputProduct.Manufacturer.TooLong", "validationErrorItem"),
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem"),
                    (InputProductValidationCodes.RegistrationCodeTooLong, "validationErrorItem"),
                    (InputProductValidationCodes.VietGapPermittedStatusInvalidValue, "validationErrorItem"),
                    (InputProductValidationCodes.PreHarvestIntervalDaysNegative, "validationErrorItem"),
                    (InputProductValidationCodes.ReEntryIntervalHoursNegative, "validationErrorItem"),
                    (InputProductValidationCodes.UsageRestrictionNoteTooLong, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputProduct.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InputProducts_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.UpdateAsync),
            OperationId = "InputProducts_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InputProduct.ProductName.Required", "validationErrorItem"),
                    ("InputProduct.ProductName.TooLong", "validationErrorItem"),
                    ("InputProduct.Category.Required", "validationErrorItem"),
                    ("InputProduct.Category.TooLong", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.Required", "validationErrorItem"),
                    ("InputProduct.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InputProduct.Brand.TooLong", "validationErrorItem"),
                    ("InputProduct.Manufacturer.TooLong", "validationErrorItem"),
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem"),
                    (InputProductValidationCodes.RegistrationCodeTooLong, "validationErrorItem"),
                    (InputProductValidationCodes.VietGapPermittedStatusInvalidValue, "validationErrorItem"),
                    (InputProductValidationCodes.PreHarvestIntervalDaysNegative, "validationErrorItem"),
                    (InputProductValidationCodes.ReEntryIntervalHoursNegative, "validationErrorItem"),
                    (InputProductValidationCodes.UsageRestrictionNoteTooLong, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("InputProduct.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InputProducts_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.UpdateStatusAsync),
            OperationId = "InputProducts_UpdateStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.IsActive.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InputProduct.AlreadyActive", "errorCode"),
                    ("InputProduct.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InputProducts_Delete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InputProductsController),
            ActionMethodName = nameof(InputProductsController.DeleteAsync),
            OperationId = "InputProducts_Delete",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InputProduct.Id.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.Required", "validationErrorItem"),
                    ("InputProduct.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InputProduct.InUse", "errorCode")
                ]
            }
        },
        ["InventoryItems_GetItems"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetItemsAsync),
            OperationId = "InventoryItems_GetItems",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("InventoryItem.ItemType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Status.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.SortBy.InvalidValue", "validationErrorItem"),
                    ("Common.SortDirection.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["InventoryItems_GetItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetItemAsync),
            OperationId = "InventoryItems_GetItem",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },
        ["InventoryItems_GetMovements"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetMovementsAsync),
            OperationId = "InventoryItems_GetMovements",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.FromDate.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ToDate.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ToDate.BeforeFromDate", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },
        ["InventoryItems_CreateItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateItemAsync),
            OperationId = "InventoryItems_CreateItem",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemType.Required", "validationErrorItem"),
                    ("InventoryItem.ItemType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.InputProductId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.InputProductInactive", "errorCode"),
                    ("InventoryItem.ProductAlreadyMapped", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_UpdateItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.UpdateItemAsync),
            OperationId = "InventoryItems_UpdateItem",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.InputProductId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode"),
                    ("InventoryItem.UnitCannotBeChanged", "errorCode"),
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.InputProductInactive", "errorCode"),
                    ("InventoryItem.ProductAlreadyMapped", "errorCode"),
                    ("InventoryItem.ConversionFactorLocked", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_UpdateItemStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.UpdateItemStatusAsync),
            OperationId = "InventoryItems_UpdateItemStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.IsActive.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.AlreadyActive", "errorCode"),
                    ("InventoryItem.AlreadyRetired", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_RecordMaterialReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordMaterialReceiptAsync),
            OperationId = "InventoryItems_RecordMaterialReceipt",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.ReceivedAt.Required", "validationErrorItem"),
                    ("InventoryItem.ReceivedAt.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PackageQuantity.Required", "validationErrorItem"),
                    ("InventoryItem.PackageQuantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PackagePrice.Required", "validationErrorItem"),
                    ("InventoryItem.PackagePrice.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.SourceType.Required", "validationErrorItem"),
                    ("InventoryItem.SourceType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.PackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.PackageUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.QuantityPerPackage.Required", "validationErrorItem"),
                    ("InventoryItem.QuantityPerPackage.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidConversionFactor", "errorCode"),
                    ("InventoryItem.InvalidReceiptPrice", "errorCode"),
                    ("InventoryItem.ReceiptValueOutOfRange", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_RecordToolPurchase"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordToolPurchaseAsync),
            OperationId = "InventoryItems_RecordToolPurchase",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.PurchasedAt.Required", "validationErrorItem"),
                    ("InventoryItem.PurchasedAt.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Quantity.Required", "validationErrorItem"),
                    ("InventoryItem.Quantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Amount.Required", "validationErrorItem"),
                    ("InventoryItem.Amount.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidToolQuantity", "errorCode"),
                    ("InventoryItem.InvalidToolPrice", "errorCode"),
                    ("InventoryItem.ToolPurchaseValueOutOfRange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_RecordStockAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordStockAdjustmentAsync),
            OperationId = "InventoryItems_RecordStockAdjustment",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.PhysicalQuantity.Required", "validationErrorItem"),
                    ("InventoryItem.PhysicalQuantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Reason.Required", "validationErrorItem"),
                    ("InventoryItem.Reason.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.Note.RequiredForOtherReason", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.AdjustmentValueOutOfRange", "errorCode"),
                    ("InventoryItem.AdjustmentNoChange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["InventoryItems_RecordToolStatusChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordToolStatusChangeAsync),
            OperationId = "InventoryItems_RecordToolStatusChange",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.Quantity.Required", "validationErrorItem"),
                    ("InventoryItem.Quantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.FromStatus.Required", "validationErrorItem"),
                    ("InventoryItem.FromStatus.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ToStatus.Required", "validationErrorItem"),
                    ("InventoryItem.ToStatus.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidTransition", "errorCode"),
                    ("InventoryItem.InsufficientSourcePool", "errorCode"),
                    ("InventoryItem.ToolStatusValueOutOfRange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetPagedAsync),
            OperationId = "CareTasks_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.MemberOrchardIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CareTaskValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (CareTaskValidationCodes.StatusInvalidValue, "validationErrorItem"),
                    (CareTaskValidationCodes.TaskTypeInvalidValue, "validationErrorItem"),
                    (CareTaskValidationCodes.FromDateGreaterThanToDate, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["CareTasks_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetByIdAsync),
            OperationId = "CareTasks_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ]
            }
        },
        ["CareTasks_CreateRoutine"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CreateRoutineAsync),
            OperationId = "CareTasks_CreateRoutine",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.TargetScopeInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.CropSeasonIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.CropSeasonStageIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetZoneIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetRowIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetPlantIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.InvalidStructuralAdjustmentInterval.Code, "errorCode"),
                    (CareTaskErrors.AmbiguousCarePlanAdjustment.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.NotFoundCode, "errorCode"),
                    (CropSeasonErrors.StageNotFound.Code, "errorCode"),
                    (CropSeasonErrors.CareActionNotFound.Code, "errorCode"),
                    (ZoneErrors.NotFoundCode, "errorCode"),
                    (PlantingRowErrors.NotFoundCode, "errorCode"),
                    (PlantErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (CareTaskErrors.CropSeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode"),
                    (CareTaskErrors.ExpectedCareTaskAlreadyExists.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_Schedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ScheduleAsync),
            OperationId = "CareTasks_Schedule",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetScopeInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetZoneIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetRowIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.TargetPlantIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.SpecificPlantIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem"),
                    (CareTaskErrors.PastExecutionDateNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.InvalidResourceQuantity.Code, "errorCode"),
                    (CareTaskErrors.InvalidStructuralAdjustmentInterval.Code, "errorCode"),
                    (CareTaskErrors.AmbiguousCarePlanAdjustment.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode"),
                    (ZoneErrors.NotFoundCode, "errorCode"),
                    (PlantingRowErrors.NotFoundCode, "errorCode"),
                    (PlantErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["CareTasks_UpdateDetails"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UpdateDetailsAsync),
            OperationId = "CareTasks_UpdateDetails",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ExecutionMethodInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.WorkInstructionsTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesElementRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesItemIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesInvalidQuantity, "validationErrorItem"),
                    (CareTaskValidationCodes.PlannedResourcesDuplicateItem, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.DetailsLockedAfterStart.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_UpdateNotes"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UpdateNotesAsync),
            OperationId = "CareTasks_UpdateNotes",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.NotesTooLong, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_Reschedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RescheduleAsync),
            OperationId = "CareTasks_Reschedule",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.NewExecutionDateRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (CareTaskErrors.PastExecutionDateNotAllowed.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CancelAsync),
            OperationId = "CareTasks_Cancel",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.CancellationReasonRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.CancellationReasonTooLong, "validationErrorItem"),
                    (CareTaskErrors.CancellationReasonRequired.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetPhotoAsync),
            OperationId = "CareTasks_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_Start"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.StartAsync),
            OperationId = "CareTasks_Start",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.UploadPhotoAsync),
            OperationId = "CareTasks_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.FileSourceRequired, "validationErrorItem"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeFailed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeTimeout.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UploadInProgress.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code, "errorCode")
                ],
                [410] =
                [
                    (CareTaskErrors.PhotoAttachment.LeaseExpired.Code, "errorCode")
                ],
                [413] =
                [
                    (ApiErrorCodes.InvalidInput, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [422] =
                [
                    (CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, "errorCode")
                ],
                [429] =
                [
                    (StorageErrors.DailyIngestionCeilingExceeded.Code, "errorCode")
                ],
                [500] =
                [
                    (StorageErrors.LockFailed.Code, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.IngressBusy.Code, "errorCode"),
                    (StorageErrors.DecoderBusy.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode"),
                    (StorageErrors.LockTimeout.Code, "errorCode"),
                    (StorageErrors.LockCancelled.Code, "errorCode"),
                    (StorageErrors.DatabaseUnavailable.Code, "errorCode"),
                    (StorageErrors.CommitAmbiguous.Code, "errorCode")
                ],
                [507] =
                [
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_Complete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CompleteAsync),
            OperationId = "CareTasks_Complete",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit, "validationErrorItem"),
                    (CareTaskValidationCodes.CompletionNotesMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskErrors.CompletionReportRequired.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_Rework"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ReworkAsync),
            OperationId = "CareTasks_Rework",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReworkReasonRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.ReworkReasonMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskErrors.ReworkReasonRequired.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_Verify"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.VerifyAsync),
            OperationId = "CareTasks_Verify",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CareTaskValidationCodes.IdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (CareTaskValidationCodes.ResourceVerificationsItemInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.TotalLaborCostInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.ActualVerifiedDateFutureDate, "validationErrorItem"),
                    (CareTaskErrors.InvalidResourceQuantity.Code, "errorCode"),
                    (CareTaskErrors.CrossOrchardTarget.Code, "errorCode"),
                    (CareTaskErrors.DuplicateAssignment.Code, "errorCode"),
                    (CareTaskErrors.ToolQuantityMismatch.Code, "errorCode"),
                    (InventoryItemErrors.InsufficientSourcePool.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CareTasks_GetExecutedTasks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetExecutedTasksAsync),
            OperationId = "CareTasks_GetExecutedTasks",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Status.InvalidValue", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("CareTask.FromDate.OutOfRange", "validationErrorItem"),
                    ("CareTask.ToDate.OutOfRange", "validationErrorItem"),
                    ("CareTask.FromDate.GreaterThanToDate", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["CareTasks_GetLaborCost"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetLaborCostAsync),
            OperationId = "CareTasks_GetLaborCost",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode")
                ]
            }
        },
        ["CareTasks_RecordLaborCost"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RecordLaborCostAsync),
            OperationId = "CareTasks_RecordLaborCost",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CareTask.OrchardId.Required", "validationErrorItem"),
                    ("CareTask.Id.Required", "validationErrorItem"),
                    ("CareTask.RowVersion.Required", "validationErrorItem"),
                    ("CareTask.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CareTask.TotalLaborCost.Required", "validationErrorItem"),
                    ("CareTask.TotalLaborCost.OutOfRange", "validationErrorItem"),
                    ("CareTask.LaborCostNote.TooLong", "validationErrorItem"),
                    ("CareTask.CorrectionReason.TooLong", "validationErrorItem"),
                    ("CareTask.LaborCostCorrectionReasonRequired", "errorCode"),
                    ("CareTask.LaborCostUnchanged", "errorCode"),
                    ("CareTask.InvalidLaborCost", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("CareTask.LaborCostNotAllowed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["OperationalExpenses_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.GetListAsync),
            OperationId = "OperationalExpenses_GetList",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.FromDate.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.ToDate.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("OperationalExpense.Category.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["OperationalExpenses_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.GetByIdAsync),
            OperationId = "OperationalExpenses_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OperationalExpense.NotFound", "errorCode")
                ]
            }
        },
        ["OperationalExpenses_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.CreateAsync),
            OperationId = "OperationalExpenses_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.ExpenseDate.Required", "validationErrorItem"),
                    ("OperationalExpense.Amount.Required", "validationErrorItem"),
                    ("OperationalExpense.Amount.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.Category.Required", "validationErrorItem"),
                    ("OperationalExpense.Category.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.Note.TooLong", "validationErrorItem"),
                    ("OperationalExpense.RelatedCareTaskId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedZoneId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedCropSeasonId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedTarget.MultipleNotAllowed", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OperationalExpense.RelatedCareTaskCancelled", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["OperationalCostSummary_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalCostSummaryController),
            ActionMethodName = nameof(OperationalCostSummaryController.GetAsync),
            OperationId = "OperationalCostSummary_Get",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalCostSummary.OrchardId.Required", "validationErrorItem"),
                    ("OperationalCostSummary.Scope.Required", "validationErrorItem"),
                    ("OperationalCostSummary.Scope.InvalidValue", "validationErrorItem"),
                    ("OperationalCostSummary.TargetId.InvalidValue", "validationErrorItem"),
                    ("OperationalCostSummary.FromDate.Required", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.Required", "validationErrorItem"),
                    ("OperationalCostSummary.FromDate.OutOfRange", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.OutOfRange", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ]
            }
        },
        ["MaterialConsumption_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MaterialConsumptionController),
            ActionMethodName = nameof(MaterialConsumptionController.GetAsync),
            OperationId = "MaterialConsumption_Get",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MaterialConsumption.OrchardId.Required", "validationErrorItem"),
                    ("MaterialConsumption.CropSeasonId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.ZoneId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.InventoryItemId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.FromDate.OutOfRange", "validationErrorItem"),
                    ("MaterialConsumption.ToDate.OutOfRange", "validationErrorItem"),
                    ("MaterialConsumption.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },
        ["Orchards_GetCareSchedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetCareScheduleAsync),
            OperationId = "Orchards_GetCareSchedule",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.CropSeasonId.Invalid", "validationErrorItem"),
                    ("Common.ZoneId.Invalid", "validationErrorItem"),
                    ("Common.StageId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.Invalid", "validationErrorItem"),
                    ("Common.PageSize.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("CareSchedule.DateRange.Invalid", "validationErrorItem"),
                    ("CareSchedule.CareType.Invalid", "validationErrorItem"),
                    ("CareSchedule.Status.Invalid", "validationErrorItem"),
                    ("CareSchedule.OperationalState.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [503] =
                [
                    ("CareSchedule.ConsistentReadUnavailable", "errorCode")
                ]
            }
        },
        ["CropSeasons_GetCareSchedule"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.GetCareScheduleAsync),
            OperationId = "CropSeasons_GetCareSchedule",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.CropSeasonId.Invalid", "validationErrorItem"),
                    ("Common.ZoneId.Invalid", "validationErrorItem"),
                    ("Common.StageId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.Invalid", "validationErrorItem"),
                    ("Common.PageSize.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("CareSchedule.DateRange.Invalid", "validationErrorItem"),
                    ("CareSchedule.CareType.Invalid", "validationErrorItem"),
                    ("CareSchedule.Status.Invalid", "validationErrorItem"),
                    ("CareSchedule.OperationalState.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode")
                ],
                [503] =
                [
                    ("CareSchedule.ConsistentReadUnavailable", "errorCode")
                ]
            }
        },
        ["CropSeasons_ReviewStage"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.ReviewStageAsync),
            OperationId = "CropSeasons_ReviewStage",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CropSeason.Id.Required", "validationErrorItem"),
                    ("CropSeason.StageId.Required", "validationErrorItem"),
                    ("CropSeason.ReviewDate.Required", "validationErrorItem"),
                    ("CropSeason.Observations.Required", "validationErrorItem"),
                    ("CropSeason.Observations.TooLong", "validationErrorItem"),
                    ("CropSeason.Decision.Required", "validationErrorItem"),
                    ("CropSeason.Decision.Invalid", "validationErrorItem"),
                    ("CropSeason.ReviewReason.Required", "validationErrorItem"),
                    ("CropSeason.ReviewReason.TooLong", "validationErrorItem"),
                    ("CropSeason.NextReviewDate.Required", "validationErrorItem"),
                    ("CropSeason.NextReviewDate.Invalid", "validationErrorItem"),
                    ("CropSeason.RowVersion.Required", "validationErrorItem"),
                    ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CropSeason.SeasonNotActive", "errorCode"),
                    ("CropSeason.InvalidStageTransition", "errorCode"),
                    ("CropSeason.InvalidDates", "errorCode"),
                    ("CropSeason.UnfinishedTasksRemain", "errorCode"),
                    ("CropSeason.BaselineLifecycleRequired", "errorCode"),
                    ("CropSeason.BaselineLifecycleMismatch", "errorCode"),
                    ("CropSeason.LifecycleStageNotFound", "errorCode"),
                    ("CropSeason.SeasonalStageNotFound", "errorCode"),
                    ("CropSeason.InvalidCareActionInOneTimeDates", "errorCode"),
                    ("CropSeason.OneTimeExpectedDateRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode"),
                    ("CropSeason.StageNotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CropSeasonErrors.UnresolvedMandatoryObligations.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Inspections_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.CreateAsync),
            OperationId = "Inspections_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Inspection.Date.Required", "validationErrorItem"),
                    ("Inspection.Scope.Required", "validationErrorItem"),
                    ("Inspection.Scope.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Required", "validationErrorItem"),
                    ("Inspection.Result.Invalid", "validationErrorItem"),
                    ("Inspection.TargetScope.InvalidTarget", "validationErrorItem"),
                    ("Inspection.TargetZoneId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetRowId.Invalid", "validationErrorItem"),
                    ("Inspection.TargetPlantId.Invalid", "validationErrorItem"),
                    ("Inspection.PlannedCareActionId.Invalid", "validationErrorItem"),
                    ("Inspection.Notes.TooLong", "validationErrorItem"),
                    ("Inspection.FutureDateNotAllowed", "errorCode"),
                    ("Inspection.InvalidScope", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("Plant.NotFound", "errorCode"),
                    ("CareAction.NotFound", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Inspections_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.GetPagedAsync),
            OperationId = "Inspections_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.Invalid", "validationErrorItem"),
                    ("Common.PageSize.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Inspection.Scope.Invalid", "validationErrorItem"),
                    ("Inspection.Result.Invalid", "validationErrorItem"),
                    ("Inspection.DateRange.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Inspections_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InspectionsController),
            ActionMethodName = nameof(InspectionsController.GetByIdAsync),
            OperationId = "Inspections_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.InspectionId.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Inspection.NotFound", "errorCode")
                ]
            }
        },
        ["Findings_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CreateAsync),
            OperationId = "Findings_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Finding.RecordedDate.Required", "validationErrorItem"),
                    ("Finding.RecordedDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Scope.Required", "validationErrorItem"),
                    ("Finding.Scope.Invalid", "validationErrorItem"),
                    ("Finding.AffectedScope.InvalidTarget", "validationErrorItem"),
                    ("Finding.AffectedZoneId.Invalid", "validationErrorItem"),
                    ("Finding.AffectedRowId.Invalid", "validationErrorItem"),
                    ("Finding.AffectedPlantId.Invalid", "validationErrorItem"),
                    ("Finding.InspectionResultId.Invalid", "validationErrorItem"),
                    ("Finding.Description.Required", "validationErrorItem"),
                    ("Finding.Description.TooLong", "validationErrorItem"),
                    ("Finding.Notes.TooLong", "validationErrorItem"),
                    ("Finding.InvalidScope", "errorCode"),
                    ("Finding.ObservationRequired", "errorCode"),
                    ("Finding.CrossOrchardTarget", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("Plant.NotFound", "errorCode"),
                    ("Inspection.NotFound", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Findings_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetPagedAsync),
            OperationId = "Findings_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.Invalid", "validationErrorItem"),
                    ("Common.PageSize.Invalid", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Finding.Status.Invalid", "validationErrorItem"),
                    ("Finding.StatusFilter.Conflicting", "validationErrorItem"),
                    ("Finding.Scope.Invalid", "validationErrorItem"),
                    ("Finding.DateRange.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },
        ["Findings_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetByIdAsync),
            OperationId = "Findings_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ]
            }
        },
        ["Findings_AddObservation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.AddObservationAsync),
            OperationId = "Findings_AddObservation",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Finding.ObservationDate.Required", "validationErrorItem"),
                    ("Finding.ObservationDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Observation.Required", "validationErrorItem"),
                    ("Finding.Observation.TooLong", "validationErrorItem"),
                    ("Finding.RowVersion.Required", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("Finding.ObservationRequired", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Findings_Resolve"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.ResolveAsync),
            OperationId = "Findings_Resolve",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("Finding.ResolvedDate.Required", "validationErrorItem"),
                    ("Finding.ResolvedDate.FutureDateNotAllowed", "validationErrorItem"),
                    ("Finding.Observation.TooLong", "validationErrorItem"),
                    ("Finding.RowVersion.Required", "validationErrorItem"),
                    ("Finding.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Findings_CreateCorrectiveTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.CreateCorrectiveTaskAsync),
            OperationId = "Findings_CreateCorrectiveTask",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.OrchardId.Invalid", "validationErrorItem"),
                    ("Common.FindingId.Invalid", "validationErrorItem"),
                    ("CareTask.ExecutionDate.Required", "validationErrorItem"),
                    ("CareTask.ExecutionDate.PastDateNotAllowed", "validationErrorItem"),
                    ("CareTask.Treatment.Required", "validationErrorItem"),
                    ("CareTask.Treatment.TooLong", "validationErrorItem"),
                    ("CareTask.WorkInstructions.TooLong", "validationErrorItem"),
                    ("CareTask.Notes.TooLong", "validationErrorItem"),
                    ("CareTask.FindingRowVersion.Required", "validationErrorItem"),
                    ("CareTask.FindingRowVersion.InvalidFormat", "validationErrorItem"),
                    ("CareTask.PlannedResources.DuplicateItem", "validationErrorItem"),
                    ("CareTask.PlannedResources.ElementRequired", "validationErrorItem"),
                    ("CareTask.PlannedResources.ItemIdRequired", "validationErrorItem"),
                    ("CareTask.PlannedResources.InvalidQuantity", "validationErrorItem"),
                    ("CareTask.TreatmentRequired", "errorCode"),
                    ("CareTask.CrossOrchardTarget", "errorCode"),
                    ("CareTask.InvalidPlannedQuantity", "errorCode"),
                    ("CareTask.InvalidResourceQuantity", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Finding.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Finding.AlreadyResolved", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["Findings_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.UploadPhotoAsync),
            OperationId = "Findings_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (FindingValidationCodes.OrchardIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.FindingIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.PhotoFileRequired, "validationErrorItem"),
                    (FindingErrors.TooManyPhotos.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeFailed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeTimeout.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (FindingErrors.AlreadyResolved.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UploadInProgress.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code, "errorCode")
                ],
                [410] =
                [
                    (CareTaskErrors.PhotoAttachment.LeaseExpired.Code, "errorCode")
                ],
                [413] =
                [
                    (ApiErrorCodes.InvalidInput, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
                [422] =
                [
                    (CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, "errorCode")
                ],
                [429] =
                [
                    (StorageErrors.DailyIngestionCeilingExceeded.Code, "errorCode")
                ],
                [500] =
                [
                    (StorageErrors.LockFailed.Code, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.IngressBusy.Code, "errorCode"),
                    (StorageErrors.DecoderBusy.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode"),
                    (StorageErrors.LockTimeout.Code, "errorCode"),
                    (StorageErrors.LockCancelled.Code, "errorCode"),
                    (StorageErrors.DatabaseUnavailable.Code, "errorCode"),
                    (StorageErrors.CommitAmbiguous.Code, "errorCode")
                ],
                [507] =
                [
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode")
                ]
            }
        },
        ["Findings_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FindingsController),
            ActionMethodName = nameof(FindingsController.GetPhotoAsync),
            OperationId = "Findings_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (FindingValidationCodes.OrchardIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.FindingIdRequired, "validationErrorItem"),
                    (FindingValidationCodes.PhotoIdRequired, "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.NotFoundCode, "errorCode"),
                    (FindingErrors.PhotoNotFoundCode, "errorCode")
                ],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_CreateOrReturnWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.CreateOrReturnWorkerInvitationAsync),
            OperationId = "CareTasks_CreateOrReturnWorkerInvitation",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvitationNotAllowed.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_GetWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetWorkerInvitationAsync),
            OperationId = "CareTasks_GetWorkerInvitation",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.InvitationNotFound.Code, "errorCode")],
                [503] = [(WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode")]
            }
        },
        ["CareTasks_RevokeWorkerInvitation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.RevokeWorkerInvitationAsync),
            OperationId = "CareTasks_RevokeWorkerInvitation",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_GetWorkerRejoinRequests"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.GetWorkerRejoinRequestsAsync),
            OperationId = "CareTasks_GetWorkerRejoinRequests",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] = [(WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode")]
            }
        },
        ["CareTasks_ApproveWorkerRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ApproveWorkerRejoinRequestAsync),
            OperationId = "CareTasks_ApproveWorkerRejoinRequest",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.SelectedWorkerIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode"),
                    (WorkerErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.RequestNotPending.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
                ],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_DenyWorkerRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.DenyWorkerRejoinRequestAsync),
            OperationId = "CareTasks_DenyWorkerRejoinRequest",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.RequestNotPending.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
                ],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["CareTasks_ReserveWorkerRejoinAdmission"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CareTasksController),
            ActionMethodName = nameof(CareTasksController.ReserveWorkerRejoinAdmissionAsync),
            OperationId = "CareTasks_ReserveWorkerRejoinAdmission",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.AdmissionReceiptIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.AdmissionReceiptIdTooLong, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.InvalidStatusTransition.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionReceiptUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionSeatBusy.Code, "errorCode")
                ],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_Bootstrap"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.BootstrapAsync),
            OperationId = "WorkerPortal_Bootstrap",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [(WorkerPortalErrors.InvitationRejected.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_JoinTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.JoinTaskAsync),
            OperationId = "WorkerPortal_JoinTask",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberMaxLength, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    (WorkerPortalErrors.JoinIntentMismatch.Code, "errorCode"),
                    (WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code, "errorCode")
                ],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_CreateRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CreateRejoinRequestAsync),
            OperationId = "WorkerPortal_CreateRejoinRequest",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NameMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhoneNumberMaxLength, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [(WorkerPortalErrors.JoinIntentMismatch.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetRejoinRequestStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetRejoinRequestStatusAsync),
            OperationId = "WorkerPortal_GetRejoinRequestStatus",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.RequestNotFound.Code, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] = [(WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode")]
            }
        },
        ["WorkerPortal_RedeemRejoinRequest"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.RedeemRejoinRequestAsync),
            OperationId = "WorkerPortal_RedeemRejoinRequest",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.RequestIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.BodyNotAllowed, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (CareTaskErrors.NotFoundCode, "errorCode"),
                    (WorkerPortalErrors.RequestNotFound.Code, "errorCode"),
                    (WorkerErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (WorkerPortalErrors.RejoinNotReady.Code, "errorCode"),
                    (WorkerPortalErrors.RejoinDenied.Code, "errorCode"),
                    (WorkerPortalErrors.RequestExpired.Code, "errorCode")
                ],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetTaskDetail"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetTaskDetailAsync),
            OperationId = "WorkerPortal_GetTaskDetail",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetProgressUpdates"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetProgressUpdatesAsync),
            OperationId = "WorkerPortal_GetProgressUpdates",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_CreateProgressUpdate"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CreateProgressUpdateAsync),
            OperationId = "WorkerPortal_CreateProgressUpdate",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NoteRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.NoteMaxLength, "validationErrorItem"),
                    (WorkerPortalValidationCodes.IssueFlagRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.IssueFlagInvalid, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetResources"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetResourcesAsync),
            OperationId = "WorkerPortal_GetResources",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetTargetPlants"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetTargetPlantsAsync),
            OperationId = "WorkerPortal_GetTargetPlants",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageWindowExceeded, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_UploadPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.UploadPhotoAsync),
            OperationId = "WorkerPortal_UploadPhoto",
            HasRequestBody = true,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.FileSourceRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidImageEnvelope.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeFailed.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.DecodeTimeout.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (CareTaskErrors.PhotoAttachment.UploadInProgress.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code, "errorCode")
                ],
                [410] = [(CareTaskErrors.PhotoAttachment.LeaseExpired.Code, "errorCode")],
                [413] = [(ApiErrorCodes.InvalidInput, "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [422] = [(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode"), (StorageErrors.DailyIngestionCeilingExceeded.Code, "errorCode")],
                [500] = [(StorageErrors.LockFailed.Code, "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode"),
                    (StorageErrors.IngressBusy.Code, "errorCode"),
                    (StorageErrors.DecoderBusy.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode"),
                    (StorageErrors.LockTimeout.Code, "errorCode"),
                    (StorageErrors.LockCancelled.Code, "errorCode"),
                    (StorageErrors.DatabaseUnavailable.Code, "errorCode"),
                    (StorageErrors.CommitAmbiguous.Code, "errorCode")
                ],
                [507] = [(StorageErrors.CapacityUnknownOrExceeded.Code, "errorCode")]
            }
        },
        ["WorkerPortal_GetPhoto"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetPhotoAsync),
            OperationId = "WorkerPortal_GetPhoto",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (StorageErrors.BlobUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_CompleteTask"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.CompleteTaskAsync),
            OperationId = "WorkerPortal_CompleteTask",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate, "validationErrorItem"),
                    (CareTaskValidationCodes.CompletionNotesMaxLength, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (CareTaskValidationCodes.RowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.DuplicateField, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem"),
                    (CareTaskErrors.CompletionReportRequired.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, "errorCode"),
                    (CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), (CareTaskErrors.InvalidStatusTransition.Code, "errorCode")],
                [413] = [("Common.InvalidInput", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.SecurityStateUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CommitAmbiguous.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode"),
                    (StorageErrors.BlobUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetCompletionHistory"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCompletionHistoryAsync),
            OperationId = "WorkerPortal_GetCompletionHistory",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetCurrentCompletion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionAsync),
            OperationId = "WorkerPortal_GetCurrentCompletion",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetCurrentCompletionPhotos"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionPhotosAsync),
            OperationId = "WorkerPortal_GetCurrentCompletionPhotos",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetCurrentCompletionTextChunks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetCurrentCompletionTextChunksAsync),
            OperationId = "WorkerPortal_GetCurrentCompletionTextChunks",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.CompletionTextFieldInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetHistoryCompletionPhotos"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetHistoryCompletionPhotosAsync),
            OperationId = "WorkerPortal_GetHistoryCompletionPhotos",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryOrdinalInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["WorkerPortal_GetHistoryCompletionTextChunks"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(WorkerPortalController),
            ActionMethodName = nameof(WorkerPortalController.GetHistoryCompletionTextChunksAsync),
            OperationId = "WorkerPortal_GetHistoryCompletionTextChunks",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (ApiErrorCodes.InvalidInputType, "validationErrorItem"),
                    (WorkerPortalValidationCodes.TaskIdRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryOrdinalInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.CompletionTextFieldInvalid, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionRequired, "validationErrorItem"),
                    (WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (WorkerPortalValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
                    (WorkerPortalApiErrorCodes.UnknownField, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode"), (WorkerPortalErrors.CredentialRejected.Code, "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [(CareTaskErrors.NotFoundCode, "errorCode"), (WorkerPortalErrors.CompletionRecordNotFound.Code, "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [429] = [("Common.TooManyRequests", "errorCode")],
                [503] =
                [
                    (WorkerPortalErrors.RateLimitUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.CoordinationUnavailable.Code, "errorCode"),
                    (WorkerPortalErrors.ProjectionUnavailable.Code, "errorCode")
                ]
            }
        },
        ["HarvestGrades_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.GetListAsync),
            OperationId = "HarvestGrades_GetList",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ]
            }
        },
        ["HarvestGrades_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.GetByIdAsync),
            OperationId = "HarvestGrades_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ]
            }
        },
        ["HarvestGrades_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.CreateAsync),
            OperationId = "HarvestGrades_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeName.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeName.TooLong", "validationErrorItem"),
                    ("HarvestGrade.GradeOrder.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeOrder.OutOfRange", "validationErrorItem"),
                    ("HarvestGrade.Description.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Variety.Inactive", "errorCode"),
                    ("HarvestGrade.LimitExceeded", "errorCode"),
                    ("HarvestGrade.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["HarvestGrades_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.UpdateAsync),
            OperationId = "HarvestGrades_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.Id.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeName.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeName.TooLong", "validationErrorItem"),
                    ("HarvestGrade.GradeOrder.Required", "validationErrorItem"),
                    ("HarvestGrade.GradeOrder.OutOfRange", "validationErrorItem"),
                    ("HarvestGrade.Description.TooLong", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.Required", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("HarvestGrade.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["HarvestGrades_Retire"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.RetireAsync),
            OperationId = "HarvestGrades_Retire",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.Id.Required", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.Required", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("HarvestGrade.AlreadyRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["HarvestGrades_Delete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestGradesController),
            ActionMethodName = nameof(HarvestGradesController.DeleteAsync),
            OperationId = "HarvestGrades_Delete",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestGrade.OrchardId.Required", "validationErrorItem"),
                    ("HarvestGrade.VarietyId.Required", "validationErrorItem"),
                    ("HarvestGrade.Id.Required", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.Required", "validationErrorItem"),
                    ("HarvestGrade.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Variety.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("HarvestGrade.CannotDeleteReferenced", "errorCode")
                ]
            }
        },
        ["HarvestRecords_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestRecordsController),
            ActionMethodName = nameof(HarvestRecordsController.GetListAsync),
            OperationId = "HarvestRecords_GetList",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestRecord.CropSeasonId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode")
                ]
            }
        },
        ["HarvestRecords_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestRecordsController),
            ActionMethodName = nameof(HarvestRecordsController.GetByIdAsync),
            OperationId = "HarvestRecords_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestRecord.CropSeasonId.Required", "validationErrorItem"),
                    ("HarvestRecord.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode"),
                    ("HarvestRecord.NotFound", "errorCode")
                ]
            }
        },
        ["HarvestRecords_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestRecordsController),
            ActionMethodName = nameof(HarvestRecordsController.CreateAsync),
            OperationId = "HarvestRecords_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestRecord.CropSeasonId.Required", "validationErrorItem"),
                    ("HarvestRecord.HarvestDate.Required", "validationErrorItem"),
                    ("HarvestRecord.HarvestDate.InFuture", "validationErrorItem"),
                    ("HarvestRecord.MeasurementUnitId.Required", "validationErrorItem"),
                    ("HarvestRecord.EnteredQuantity.Required", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantities.TooMany", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesHarvestGradeId.Required", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesQuantityKg.Required", "validationErrorItem"),
                    ("HarvestRecord.HarvestDateBeforeSeasonStart", "errorCode"),
                    ("HarvestRecord.InvalidMassUnit", "errorCode"),
                    ("HarvestRecord.EnteredQuantityMustBePositive", "errorCode"),
                    ("HarvestRecord.EnteredQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.EnteredQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.NormalizedQuantityOverflow", "errorCode"),
                    ("HarvestRecord.GradeQuantityMustBePositive", "errorCode"),
                    ("HarvestRecord.GradeQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.GradeQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityMustBeNonNegative", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.AccumulationOverflow", "errorCode"),
                    ("HarvestRecord.ExceedsTotalHarvested", "errorCode"),
                    ("HarvestRecord.GradeVarietyMismatch", "errorCode"),
                    ("HarvestRecord.RetiredGradeNotAllowedForNewSelection", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("HarvestRecord.SeasonClosed", "errorCode"),
                    ("HarvestRecord.MeasurementUnitInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["HarvestRecords_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(HarvestRecordsController),
            ActionMethodName = nameof(HarvestRecordsController.CorrectAsync),
            OperationId = "HarvestRecords_Correct",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("HarvestRecord.CropSeasonId.Required", "validationErrorItem"),
                    ("HarvestRecord.Id.Required", "validationErrorItem"),
                    ("HarvestRecord.MeasurementUnitId.Required", "validationErrorItem"),
                    ("HarvestRecord.EnteredQuantity.Required", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantities.TooMany", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesHarvestGradeId.Required", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate", "validationErrorItem"),
                    ("HarvestRecord.GradeQuantitiesQuantityKg.Required", "validationErrorItem"),
                    ("HarvestRecord.CorrectionReason.Required", "validationErrorItem"),
                    ("HarvestRecord.CorrectionReason.TooLong", "validationErrorItem"),
                    ("HarvestRecord.RowVersion.Required", "validationErrorItem"),
                    ("HarvestRecord.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("HarvestRecord.InvalidMassUnit", "errorCode"),
                    ("HarvestRecord.EnteredQuantityMustBePositive", "errorCode"),
                    ("HarvestRecord.EnteredQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.EnteredQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.NormalizedQuantityOverflow", "errorCode"),
                    ("HarvestRecord.GradeQuantityMustBePositive", "errorCode"),
                    ("HarvestRecord.GradeQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.GradeQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityMustBeNonNegative", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityScaleExceeded", "errorCode"),
                    ("HarvestRecord.DiscardedQuantityExceedsAllowedRange", "errorCode"),
                    ("HarvestRecord.AccumulationOverflow", "errorCode"),
                    ("HarvestRecord.ExceedsTotalHarvested", "errorCode"),
                    ("HarvestRecord.GradeVarietyMismatch", "errorCode"),
                    ("HarvestRecord.RetiredGradeNotAllowedForNewSelection", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode"),
                    ("HarvestRecord.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("HarvestGrade.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("HarvestRecord.MeasurementUnitInactive", "errorCode"),
                    ("HarvestRecord.BelowDeliveredQuantity", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
        ["CropSeasonResults_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonResultsController),
            ActionMethodName = nameof(CropSeasonResultsController.GetAsync),
            OperationId = "CropSeasonResults_Get",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("CropSeason.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CropSeason.NotFound", "errorCode")
                ]
            }
        },
        ["ContractDocumentUploads_Upload"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractDocumentUploadsController),
            ActionMethodName = nameof(ContractDocumentUploadsController.UploadAsync),
            OperationId = "ContractDocumentUploads_Upload",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.InvalidFileContent", "errorCode"), ("Attachment.UnsupportedFileType", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [413] = [("Storage.PayloadTooLarge", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["ContractDocumentUploads_GetReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractDocumentUploadsController),
            ActionMethodName = nameof(ContractDocumentUploadsController.GetReceiptAsync),
            OperationId = "ContractDocumentUploads_GetReceipt",
            HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.UploadNotFound", "errorCode")]
            }
        },
        ["SupplementaryRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.CreateAsync),
            OperationId = "SupplementaryRequests_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem"), ("SupplementaryRequest.Field.InvalidValue", "validationErrorItem"),
                    ("SupplementaryRequest.QuantityExceedsRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode"), ("MemberOrchard.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplementaryRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.GetByIdAsync),
            OperationId = "SupplementaryRequests_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SupplementaryRequest.NotFound", "errorCode")]
            }
        },
        ["SupplementaryRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.GetPagedAsync),
            OperationId = "SupplementaryRequests_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["DeliveryLots_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.CreateAsync),
            OperationId = "DeliveryLots_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"),
                    ("DeliveryLot.CropSeasonVarietyMismatch", "errorCode"), ("DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota", "errorCode"),
                    ("DeliveryLot.OrchardNotEligibleForDelivery", "errorCode"), ("DeliveryLot.SupplementaryRequestMismatch", "errorCode"),
                    ("DeliveryLot.AllocationExceededConfirmationRequired", "errorCode"), ("DeliveryLot.HarvestUnitMismatch", "errorCode"),
                    ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode"), ("DeliveryLot.PhiEvidenceInsufficient", "errorCode"),
                    ("DeliveryLot.TermsReconfirmationRequired", "errorCode"), ("DeliveryLot.AllocationNotAccepted", "errorCode"), ("DeliveryLot.SupplementaryNotAccepted", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.GetByIdAsync),
            OperationId = "DeliveryLots_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryLot.NotFound", "errorCode")]
            }
        },
        ["DeliveryLots_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.GetPagedAsync),
            OperationId = "DeliveryLots_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["DeliveryLots_Inspect"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController),
            ActionMethodName = nameof(DeliveryLotsController.InspectAsync),
            OperationId = "DeliveryLots_Inspect",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.InvalidStatusForInspection", "errorCode"),
                    ("DeliveryLot.QualityResultRequired", "errorCode"), ("DeliveryLot.MassConservationViolation", "errorCode"), ("DeliveryLot.RejectionReasonRequired", "errorCode"),
                    ("DeliveryLot.RejectionDispositionRequired", "errorCode"), ("DeliveryLot.DestructionReasonRequired", "errorCode"), ("DeliveryLot.DowngradedPriceMissing", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.PhiViolation", "errorCode"), ("DeliveryLot.PhiEvidenceInsufficient", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.UpdateAsync),
            OperationId = "DeliveryLots_Update", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota", "errorCode"),
                    ("DeliveryLot.AllocationExceededConfirmationRequired", "errorCode"), ("DeliveryLot.ExceedsHarvestRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotEditable", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("DeliveryLot.TermsReconfirmationRequired", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_CorrectInspection"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CorrectInspectionAsync),
            OperationId = "DeliveryLots_CorrectInspection", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.QualityResultRequired", "errorCode"),
                    ("DeliveryLot.MassConservationViolation", "errorCode"), ("DeliveryLot.RejectionReasonRequired", "errorCode"),
                    ("DeliveryLot.RejectionDispositionRequired", "errorCode"), ("DeliveryLot.DestructionReasonRequired", "errorCode"), ("DeliveryLot.DowngradedPriceMissing", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotInspected", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_Receive"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.ReceiveAsync),
            OperationId = "DeliveryLots_Receive", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotDelivered", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_CorrectReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CorrectReceiptAsync),
            OperationId = "DeliveryLots_CorrectReceipt", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"), ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.NoChanges", "errorCode"), ("DeliveryLot.ReceivedQuantityInvalid", "errorCode"), ("DeliveryLot.WeighingNoteRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotReceived", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_RespondToReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.RespondToReceiptAsync),
            OperationId = "DeliveryLots_RespondToReceipt", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.TooLong", "validationErrorItem"), ("DeliveryLot.ReceiptDisputeReasonRequired", "errorCode"), ("DeliveryLot.ReceiptTextTooLong", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotReceived", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["GradeSuggestions_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(GradeSuggestionsController), ActionMethodName = nameof(GradeSuggestionsController.GetAsync),
            OperationId = "GradeSuggestions_Get", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("HarvestGrade.VarietyId.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("Variety.NotFound", "errorCode")]
            }
        },
        ["DeliveryLots_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CancelAsync),
            OperationId = "DeliveryLots_Cancel", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.Reason.Required", "validationErrorItem"),
                    ("DeliveryLot.Reason.TooLong", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("DeliveryLot.NotEditable", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_CloseRegistration"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.CloseRegistrationAsync),
            OperationId = "OfferResponses_CloseRegistration", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"), ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.RegistrationAlreadyClosed", "errorCode"), ("OrchardSupplyRequest.AlreadyClosed", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_GetOrchardAllocations"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.GetOrchardAllocationsAsync),
            OperationId = "OfferResponses_GetOrchardAllocations", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_RespondToAllocation"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RespondToAllocationAsync),
            OperationId = "OfferResponses_RespondToAllocation", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem"), ("ContractAllocation.ResponsePeriodEnded", "errorCode"), ("ContractAllocation.DeclineReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("ContractAllocation.NotFound", "errorCode")],
                [409] = [("ContractAllocation.ResponseNotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_RespondToSupplementary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RespondToSupplementaryAsync),
            OperationId = "OfferResponses_RespondToSupplementary", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("ContractAllocation.Response.InvalidValue", "validationErrorItem"), ("ContractAllocation.ResponsePeriodEnded", "errorCode"), ("ContractAllocation.DeclineReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SupplementaryRequest.NotFound", "errorCode")],
                [409] = [("ContractAllocation.ResponseNotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_RequestAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.RequestAdjustmentAsync),
            OperationId = "OfferResponses_RequestAdjustment", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("CommitmentAdjustment.Input.InvalidValue", "validationErrorItem"), ("CommitmentAdjustment.InvalidQuantity", "errorCode"), ("CommitmentAdjustment.BelowDelivered", "errorCode"), ("CommitmentAdjustment.TextRequired", "errorCode"), ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("CommitmentAdjustment.NoAcceptedAllocation", "errorCode"), ("CommitmentAdjustment.PendingExists", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OfferResponses_GetAdjustments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.GetAdjustmentsAsync),
            OperationId = "OfferResponses_GetAdjustments", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OfferResponses_DecideAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OfferResponsesController), ActionMethodName = nameof(OfferResponsesController.DecideAdjustmentAsync),
            OperationId = "OfferResponses_DecideAdjustment", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("CommitmentAdjustment.Input.InvalidValue", "validationErrorItem"), ("CommitmentAdjustment.BelowDelivered", "errorCode"), ("CommitmentAdjustment.TextRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("CommitmentAdjustment.NotFound", "errorCode")],
                [409] = [("CommitmentAdjustment.NotPending", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Allocations_Apply"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController),
            ActionMethodName = nameof(AllocationsController.ApplyAsync),
            OperationId = "Allocations_Apply",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"),
                    ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem"), ("ContractAllocation.Apply.InvalidValue", "validationErrorItem"),
                    ("ContractAllocation.BelowDeliveredQuantity", "errorCode"), ("ContractAllocation.RegistrationOpen", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"),
                    ("ContractAllocation.SnapshotStale", "errorCode"), ("ContractAllocation.ConfirmationRequired", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Allocations_Preview"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController),
            ActionMethodName = nameof(AllocationsController.PreviewAsync),
            OperationId = "Allocations_Preview",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"), ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem"),
                    ("ContractAllocation.BelowDeliveredQuantity", "errorCode"), ("ContractAllocation.RegistrationOpen", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["ContractCommitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController),
            ActionMethodName = nameof(ContractCommitmentsController.GetPagedAsync),
            OperationId = "ContractCommitments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["ContractCommitments_GetSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController),
            ActionMethodName = nameof(ContractCommitmentsController.GetSummaryAsync),
            OperationId = "ContractCommitments_GetSummary",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["Commitments_Revise"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.ReviseAsync),
            OperationId = "Commitments_Revise",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode"),
                    ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Reconfirm"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.ReconfirmAsync),
            OperationId = "Commitments_Reconfirm",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode"),
                    ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.NoReconfirmationNeeded", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Withdraw"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.WithdrawAsync),
            OperationId = "Commitments_Withdraw",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode"),
                    ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputCommitment.RegistrationClosed", "errorCode"), ("OutputCommitment.AllocationAccepted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Submit"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.SubmitAsync),
            OperationId = "Commitments_Submit",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.Items.Required", "validationErrorItem"), ("OutputCommitment.Items.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.ResponseDeadlineExpired", "errorCode"), ("OutputCommitment.SupplyRequestClosed", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode"), ("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputCommitment.AlreadyCommitted", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"),
                    ("OutputCommitment.TermsChanged", "errorCode"), ("OutputCommitment.RegistrationClosed", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.GetByIdAsync),
            OperationId = "Commitments_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")]
            }
        },
        ["Commitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController),
            ActionMethodName = nameof(CommitmentsController.GetPagedAsync),
            OperationId = "Commitments_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.SupplyRequestItemId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["SupplyRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.CreateAsync),
            OperationId = "SupplyRequests_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RequestCode.Required", "validationErrorItem"), ("OrchardSupplyRequest.RequestCode.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.Notes.TooLong", "validationErrorItem"), ("OrchardSupplyRequest.Items.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"), ("SupplyRequestItem.ResponseDeadline.ExceedsDelivery", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Common.UniqueConstraintViolation", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.UpdateAsync),
            OperationId = "SupplyRequests_Update",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Notes.TooLong", "validationErrorItem"), ("OrchardSupplyRequest.Items.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"), ("SupplyRequestItem.ResponseDeadline.ExceedsDelivery", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Publish"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.PublishAsync),
            OperationId = "SupplyRequests_Publish",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode"), ("OrchardSupplyRequest.ResponseDeadlineExpired", "errorCode"),
                    ("SupplyRequestItem.MemberPurchasePriceRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Change"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.ChangeAsync),
            OperationId = "SupplyRequests_Change", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Reason.Required", "validationErrorItem"), ("OrchardSupplyRequest.Reason.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.Required", "validationErrorItem"), ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode"), ("OrchardSupplyRequest.NoChanges", "errorCode"),
                    ("SupplyRequestItem.ResponseDeadlineNotExtended", "errorCode"), ("SupplyRequestItem.ResponseDeadlineInPast", "errorCode"),
                    ("SupplyRequestItem.ResponseDeadlineExceedsDelivery", "errorCode"), ("SupplyRequestItem.DowngradedPriceInvalid", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode"), ("SupplyRequestItem.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.AlreadyClosed", "errorCode"),
                    ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Close"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.CloseAsync),
            OperationId = "SupplyRequests_Close", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Reason.Required", "validationErrorItem"), ("OrchardSupplyRequest.Reason.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.AlreadyClosed", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"),
                    ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.GetByIdAsync),
            OperationId = "SupplyRequests_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")]
            }
        },
        ["SupplyRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.GetPagedAsync),
            OperationId = "SupplyRequests_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OrchardSupplyRequest.Status.InvalidValue", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["OutputContracts_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.CreateAsync),
            OperationId = "OutputContracts_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.ContractCode.Required", "validationErrorItem"), ("OutputContract.ContractCode.TooLong", "validationErrorItem"),
                    ("OutputContract.BuyerName.Required", "validationErrorItem"), ("OutputContract.BuyerName.TooLong", "validationErrorItem"),
                    ("OutputContract.SigningDate.Required", "validationErrorItem"), ("OutputContract.ExpiryDate.Required", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.PrecedesSigning", "validationErrorItem"), ("OutputContract.Items.Required", "validationErrorItem"),
                    ("OutputContract.Notes.TooLong", "validationErrorItem"), ("OutputContract.Items.RequiredField", "validationErrorItem"),
                    ("OutputContract.Items.InvalidValue", "validationErrorItem"), ("OutputContract.DeliveryDeadline.InPast", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("FruitType.NotFound", "errorCode"), ("Unit.NotFound", "errorCode"), ("Variety.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.CodeAlreadyExists", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetByIdAsync),
            OperationId = "OutputContracts_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OutputContracts_Complete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.CompleteAsync),
            OperationId = "OutputContracts_Complete",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.HandoverDate.Required", "validationErrorItem"),
                    ("OutputContract.HandoverDate.InFuture", "validationErrorItem"), ("OutputContract.BuyerDeliveries.Required", "validationErrorItem"),
                    ("OutputContract.BuyerDeliveries.InvalidValue", "validationErrorItem"), ("OutputContract.FinalUploadIds.Required", "validationErrorItem"),
                    ("OutputContract.FinalUploadIds.InvalidValue", "validationErrorItem"), ("OutputContract.PrimaryFinalUploadId.NotInFinalUploads", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"),
                    ("OutputContract.ContractCompletionConditionsNotMet", "errorCode"), ("OutputContract.BuyerDeliveryExceedsAcceptedQuantity", "errorCode"),
                    ("OutputContract.FinalHandoverDocumentRequired", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_CloseShort"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CloseShortAsync),
            OperationId = "OutputContracts_CloseShort", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem"), ("OutputContract.HandoverDate.Required", "validationErrorItem"),
                    ("OutputContract.HandoverDate.InFuture", "validationErrorItem"), ("OutputContract.BuyerDeliveries.Required", "validationErrorItem"),
                    ("OutputContract.BuyerDeliveries.InvalidValue", "validationErrorItem"), ("OutputContract.FinalUploadIds.InvalidValue", "validationErrorItem"),
                    ("OutputContract.PrimaryFinalUploadId.NotInFinalUploads", "validationErrorItem"), ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"),
                    ("OutputContract.DeliveryLotAwaitingInspection", "errorCode"), ("OutputContract.BuyerDeliveriesMismatch", "errorCode"),
                    ("OutputContract.BuyerDeliveryExceedsAcceptedQuantity", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CancelAsync),
            OperationId = "OutputContracts_Cancel", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("OutputContract.ContractHasDeliveryLots", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.UpdateAsync),
            OperationId = "OutputContracts_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.RowVersion.Required", "validationErrorItem"), ("OutputContract.Reason.Required", "validationErrorItem"),
                    ("OutputContract.Reason.TooLong", "validationErrorItem"),
                    ("OutputContract.BuyerName.Required", "validationErrorItem"), ("OutputContract.BuyerName.TooLong", "validationErrorItem"),
                    ("OutputContract.SigningDate.Required", "validationErrorItem"), ("OutputContract.ExpiryDate.Required", "validationErrorItem"),
                    ("OutputContract.ExpiryDate.PrecedesSigning", "validationErrorItem"), ("OutputContract.Items.Required", "validationErrorItem"),
                    ("OutputContract.Notes.TooLong", "validationErrorItem"), ("OutputContract.Items.RequiredField", "validationErrorItem"),
                    ("OutputContract.Items.InvalidValue", "validationErrorItem"), ("OutputContract.DeliveryDeadline.InPast", "validationErrorItem"),
                    ("OutputContract.UploadRowVersions.InvalidValue", "validationErrorItem"), ("OutputContract.NoChanges", "errorCode"),
                    ("ContractItem.RequiredBelowAccepted", "errorCode"), ("Attachment.InvalidUploadPurpose", "errorCode"),
                    ("Attachment.UploadExpired", "errorCode"), ("Attachment.InvalidFileContent", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractItem.NotFound", "errorCode"), ("FruitType.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"), ("Variety.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"),
                    ("ContractItem.InUse", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_GetAmendments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAmendmentsAsync),
            OperationId = "OutputContracts_GetAmendments",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OutputContracts_GetAttachments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAttachmentsAsync),
            OperationId = "OutputContracts_GetAttachments",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OutputContracts_GetAttachmentContent"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController),
            ActionMethodName = nameof(OutputContractsController.GetAttachmentContentAsync),
            OperationId = "OutputContracts_GetAttachmentContent",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Attachment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.NotFound", "errorCode"), ("Attachment.ContentNotFound", "errorCode")]
            }
        },
        ["OrchardSupplyContributions_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardSupplyContributionsController),
            ActionMethodName = nameof(OrchardSupplyContributionsController.GetPagedAsync),
            OperationId = "OrchardSupplyContributions_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("ContractItem.Id.Required", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["Fulfillment_GetContributions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FulfillmentController),
            ActionMethodName = nameof(FulfillmentController.GetContributionsAsync),
            OperationId = "Fulfillment_GetContributions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["Fulfillment_GetSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FulfillmentController),
            ActionMethodName = nameof(FulfillmentController.GetSummaryAsync),
            OperationId = "Fulfillment_GetSummary",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"),
                    ("ContractItem.Id.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["PlantPositions_DeletePosition"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.DeletePositionAsync),
            OperationId = "PlantPositions_DeletePosition",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.PositionId.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode"),
                    ("PlantPosition.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotDeleteWithActivePlant", "errorCode"),
                    ("PlantPosition.ConcurrencyConflict", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["PlantPositions_ClearRowPositions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantPositionsController),
            ActionMethodName = nameof(PlantPositionsController.ClearRowPositionsAsync),
            OperationId = "PlantPositions_ClearRowPositions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantPosition.OrchardId.Required", "validationErrorItem"),
                    ("PlantPosition.ZoneId.Required", "validationErrorItem"),
                    ("PlantPosition.RowId.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.Required", "validationErrorItem"),
                    ("PlantPosition.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("PlantingRow.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("PlantPosition.CannotClearRowWithActivePlants", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["Orchards_RelocateOrchard"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.RelocateOrchardAsync),
            OperationId = "Orchards_RelocateOrchard",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Orchard.OrchardId.Required", "validationErrorItem"),
                    ("Orchard.TargetCenter.Required", "validationErrorItem"),
                    ("Orchard.TargetCenter.InvalidFormat", "validationErrorItem"),
                    ("Orchard.TargetCenter.LongitudeOutOfRange", "validationErrorItem"),
                    ("Orchard.TargetCenter.LatitudeOutOfRange", "validationErrorItem"),
                    ("Orchard.BoundaryRowVersion.Required", "validationErrorItem"),
                    ("Orchard.BoundaryRowVersion.InvalidFormat", "validationErrorItem"),
                    ("MemberOrchard.InvalidBoundaryGeometry", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("MemberOrchard.BoundaryRequiredForRelocation", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["PlantingRows_PreviewAutoGenerateLayout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.PreviewAutoGenerateLayoutAsync),
            OperationId = "PlantingRows_PreviewAutoGenerateLayout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.Required", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.Required", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.RowCount.Required", "validationErrorItem"),
                    ("PlantingRow.RowCount.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.Required", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BoundaryMarginMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.InsufficientAreaForAutoLayout", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["PlantingRows_AutoGenerateLayout"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.AutoGenerateLayoutAsync),
            OperationId = "PlantingRows_AutoGenerateLayout",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.Required", "validationErrorItem"),
                    ("PlantingRow.DirectionMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.Required", "validationErrorItem"),
                    ("PlantingRow.ReferenceEdgeIndex.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.Required", "validationErrorItem"),
                    ("PlantingRow.BearingDegrees.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.RowSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.RowCount.Required", "validationErrorItem"),
                    ("PlantingRow.RowCount.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.RowSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.Required", "validationErrorItem"),
                    ("PlantingRow.PositionSizingMode.InvalidValue", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.Required", "validationErrorItem"),
                    ("PlantingRow.PositionsPerRow.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.Required", "validationErrorItem"),
                    ("PlantingRow.PlantSpacingMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.BoundaryMarginMeters.OutOfRange", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowNamePrefix.InvalidUnicode", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem"),
                    ("Zone.InsufficientAreaForAutoLayout", "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Orchards_CreateLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.CreateLayoutVersionAsync),
            OperationId = "Orchards_CreateLayoutVersion",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.InvalidUnicode", "validationErrorItem"),
                    ("OrchardLayoutVersion.Notes.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.CropSeasonId.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OrchardLayoutVersion.MaxManualVersionsExceeded", "errorCode"),
                    ("Zone.MapReadLimitExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Orchards_GetLayoutVersions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetLayoutVersionsAsync),
            OperationId = "Orchards_GetLayoutVersions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("OrchardLayoutVersion.CropSeasonId.InvalidValue", "validationErrorItem"),
                    ("OrchardLayoutVersion.SourceType.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["Orchards_GetLayoutVersionById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.GetLayoutVersionByIdAsync),
            OperationId = "Orchards_GetLayoutVersionById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] = [("Zone.MapReadLimitExceeded", "errorCode")]
            }
        },
        ["Orchards_UpdateLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.UpdateLayoutVersionAsync),
            OperationId = "Orchards_UpdateLayoutVersion",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.TooLong", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionName.InvalidUnicode", "validationErrorItem"),
                    ("OrchardLayoutVersion.Notes.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] = [("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Orchards_DeleteLayoutVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardsController),
            ActionMethodName = nameof(OrchardsController.DeleteLayoutVersionAsync),
            OperationId = "Orchards_DeleteLayoutVersion",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OrchardLayoutVersion.OrchardId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OrchardLayoutVersion.CannotDeleteSystemVersion", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode")
                ]
            }
        },
        ["PlantingRows_CopyLayoutFromVersion"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(PlantingRowsController),
            ActionMethodName = nameof(PlantingRowsController.CopyLayoutFromVersionAsync),
            OperationId = "PlantingRows_CopyLayoutFromVersion",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("PlantingRow.OrchardId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.VersionId.Required", "validationErrorItem"),
                    ("OrchardLayoutVersion.SourceZoneId.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.Required", "validationErrorItem"),
                    ("PlantingRow.ZoneRowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.NotFound", "errorCode"),
                    ("OrchardLayoutVersion.SourceZoneNotFoundInVersion", "errorCode")
                ],
                [409] =
                [
                    ("MemberOrchard.OrchardInactive", "errorCode"),
                    ("Zone.AlreadyHasPlantingRows", "errorCode"),
                    ("Zone.VersionLayoutIncompatibleWithCurrentPolygon", "errorCode"),
                    ("PlantingRow.NameAlreadyExists", "errorCode"),
                    ("PlantPosition.ResourceBudgetExceeded", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["VarietyLifecycles_AcknowledgeAdoption"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.AcknowledgeAdoptionAsync),
            OperationId = "VarietyLifecycles_AcknowledgeAdoption",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode"),
                    (VarietyLifecycleErrors.NotFoundCode, "errorCode"),
                    (VarietyLifecycleErrors.AdoptionNotFoundCode, "errorCode")
                ],
                [409] =
                [
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.AdoptionSupersededCode, "errorCode")
                ]
            }
        },
        ["VarietyLifecycles_GetExceptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetExceptionsAsync),
            OperationId = "VarietyLifecycles_GetExceptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (CommonValidationCodes.PageNumberOutOfRange, "validationErrorItem"),
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["VarietyLifecycles_ReviewException"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.ReviewExceptionAsync),
            OperationId = "VarietyLifecycles_ReviewException",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ExceptionDecisionRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ExceptionDecisionInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReviewDecisionNoteRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReviewDecisionNoteTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReviewerCredentialRefRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReviewerCredentialRefTooLong, "validationErrorItem"),
                    (CropSeasonErrors.InvalidDates.Code, "errorCode"),
                    (CropSeasonErrors.AdjustmentReasonRequired.Code, "errorCode")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (VarietyLifecycleErrors.ExceptionAdjustmentNotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (VarietyLifecycleErrors.ExceptionAlreadyReviewedCode, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode"),
                    (CropSeasonErrors.SeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.InvalidAdjustmentStatusTransition.Code, "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Reports_GetProtocolCompliance"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ReportsController),
            ActionMethodName = nameof(ReportsController.GetProtocolComplianceAsync),
            OperationId = "Reports_GetProtocolCompliance",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (ProtocolComplianceValidationCodes.SeasonStatusInvalidValue, "validationErrorItem"),
                    (ProtocolComplianceValidationCodes.PeriodEndBeforeStart, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["Reports_GetOrchardProtocolComplianceDetail"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ReportsController),
            ActionMethodName = nameof(ReportsController.GetOrchardProtocolComplianceDetailAsync),
            OperationId = "Reports_GetOrchardProtocolComplianceDetail",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    (ProtocolComplianceValidationCodes.OrchardIdRequired, "validationErrorItem"),
                    (ProtocolComplianceValidationCodes.SeasonStatusInvalidValue, "validationErrorItem"),
                    (ProtocolComplianceValidationCodes.PeriodEndBeforeStart, "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    (MemberOrchardErrors.NotFoundCode, "errorCode")
                ]
            }
        },
    };

    [Test]
    public void ProductionRegistry_ShouldContainRegisterPlantsMapping_WithoutTestMutation()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;
        var key = (typeof(PlantsController), nameof(PlantsController.RegisterPlantsAsync));
        Assert.That(registry.Mappings.ContainsKey(key), Is.True,
            "Plants_RegisterPlants must be mapped in production OpenApiErrorMappingRegistry.");
        Assert.That(registry.Mappings[key].ExpectedOperationId, Is.EqualTo("Plants_RegisterPlants"));
    }

    [Test]
    public void AllOperations_MustBeMapped()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        Assert.That(_authoritativeExpectedErrorMatrix, Has.Count.EqualTo(ExpectedMergedOperationCount),
            "The oracle must retain all 285 merged operations across develop FE-02/FE-05, VietGAP/PHI/Layout/MandatoryCare and FE-02 waves 1-2.");
        Assert.That(registry.Mappings, Has.Count.EqualTo(_authoritativeExpectedErrorMatrix.Count),
            "Registry operation count must match the reviewed oracle.");

        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName);
            Assert.That(mapping, Is.Not.Null, $"Mapping for operation '{opId}' must be registered.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for action '{spec.ActionMethodName}'.");
        }
    }

    [Test]
    public void ActionLinkage_AllControllerActions_MustMatchRegistryAndOracleBidirectionally()
    {
        var discoveredActions = _discoveredActionDescriptors;

        Assert.That(discoveredActions, Has.Count.EqualTo(_authoritativeExpectedErrorMatrix.Count),
            "Discovered API controller actions must match the reviewed oracle count.");

        var registry = OpenApiErrorMappingRegistry.Instance;

        // 1. Every discovered controller action descriptor must be registered with exact matching ExpectedOperationId
        foreach (var cad in discoveredActions)
        {
            var controllerType = cad.ControllerTypeInfo.AsType();
            var method = cad.MethodInfo;
            var computedOpId = $"{cad.ControllerName}_{cad.ActionName}";

            var mapping = registry.FindMapping(controllerType, method.Name);
            Assert.That(mapping, Is.Not.Null,
                $"Missing registry mapping for controller action '{controllerType.Name}.{method.Name}'.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(computedOpId),
                $"OperationId mismatch for '{controllerType.Name}.{method.Name}'. Computed '{computedOpId}', registry has '{mapping.ExpectedOperationId}'.");
            Assert.That(mapping.ExpectedOperationId, Is.EqualTo($"{cad.ControllerName}_{cad.ActionName}"),
                $"ControllerActionDescriptor naming mismatch for '{controllerType.Name}.{method.Name}'.");
        }

        // 2. Bidirectional: no orphan mappings in registry without a discovered controller action descriptor
        foreach (var ((controllerType, actionMethodName), mapping) in registry.Mappings)
        {
            var match = discoveredActions.FirstOrDefault(cad =>
                cad.ControllerTypeInfo.AsType() == controllerType && cad.MethodInfo.Name == actionMethodName);
            Assert.That(match, Is.Not.Null,
                $"Orphan mapping in registry: '{controllerType.Name}.{actionMethodName}' has no matching MVC controller action descriptor.");
        }
    }

    [Test]
    public void EffectiveMapping_MustMatchAuthoritativeOracle()
    {
        VerifyRegistryAgainstOracle(OpenApiErrorMappingRegistry.Instance.Mappings, _authoritativeExpectedErrorMatrix);
    }

    [Test]
    public void AllRequestBodyOperations_MustHave415AndContentNegotiationProfile()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        var bodyOps = _authoritativeExpectedErrorMatrix
            .Where(x => x.Value.HasRequestBody)
            .ToList();

        Assert.That(bodyOps, Has.Count.EqualTo(117 + 1 + 4 + 6 + 1 + 3 + 1 + 2 + 2 + 2 + 1 + 1 + 1 + 3 + 5),
            "The 133 HEAD request-body operations, 8 develop FE-02, 3 FE-02 wave 2 and 5 FE-02 wave 3 request-body operations must declare request body contracts.");
        Assert.That(bodyOps.Where(entry => entry.Value.ControllerType == typeof(PhiEvidenceController)).Select(entry => entry.Key),
            Is.EquivalentTo(_expectedPhiEvidenceBodyOperations));

        foreach (var (opId, spec) in bodyOps)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName)!;
            Assert.That(mapping.AppliedProfiles, Does.Contain("common-content-negotiation"),
                $"Body operation '{opId}' must include 'common-content-negotiation' profile.");

            Assert.That(spec.StatusErrors.ContainsKey(415), Is.True,
                $"Body operation '{opId}' must declare status 415 in authoritative oracle.");
        }
    }

    internal static string? ResolveOpenApiJsonPath([CallerFilePath] string sourceFilePath = "")
    {
        var candidateRoots = new List<string?>
        {
            TestContext.CurrentContext.TestDirectory,
            Path.GetDirectoryName(sourceFilePath)
        };

        foreach (var startRoot in candidateRoots)
        {
            if (string.IsNullOrWhiteSpace(startRoot))
            {
                continue;
            }

            var dir = new DirectoryInfo(startRoot);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "src", "Api", "openapi.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    [Test]
    public void OpenApiDocument_ShouldContainUc049PathsAndSchemas()
    {
        var openApiPath = ResolveOpenApiJsonPath();

        Assert.That(openApiPath, Is.Not.Null, "Could not locate src/Api/openapi.json from TestDirectory or CallerFilePath.");

        var bytes = File.ReadAllBytes(openApiPath!);
        var hasUtf8Bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var hasCr = Array.IndexOf(bytes, (byte)'\r') >= 0;

        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var operationCount = paths.EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject())
            .Count(op => op.Name is "get" or "post" or "put" or "patch" or "delete");

        var hasOverviewPath = paths.TryGetProperty("/api/crop-seasons/{id}/care-plan", out var overviewPath);
        var hasAdjustmentsPath = paths.TryGetProperty("/api/crop-seasons/{id}/care-plan/adjustments", out var adjustmentsPath);

        var hasStartPath = paths.TryGetProperty("/api/care-tasks/{id}/start", out var startPath);
        var hasCompletePath = paths.TryGetProperty("/api/care-tasks/{id}/complete", out var completePath);
        var hasReworkPath = paths.TryGetProperty("/api/care-tasks/{id}/rework", out var reworkPath);
        var hasVerifyPath = paths.TryGetProperty("/api/care-tasks/{id}/verify", out var verifyPath);
        var hasPhotosPath = paths.TryGetProperty("/api/care-tasks/{id}/photos", out var photosPath);
        var hasPhotoByIdPath = paths.TryGetProperty("/api/care-tasks/{id}/photos/{photoId}", out var photoByIdPath);

        var schemas = root.GetProperty("components").GetProperty("schemas");
        string[] expectedSchemas =
        [
            "AdjustCarePlanRequestDto",
            "AdjustCarePlanResponseDto",
            "SeasonalCarePlanDetailDto",
            "SeasonalCarePlanActiveStageDto",
            "SeasonalCarePlanExpectedCareItemDto",
            "PagedAdjustmentsDto",
            "CarePlanAdjustmentDto",
            "StartCareTaskRequestDto",
            "CompleteCareTaskRequestDto",
            "RequestCareTaskReworkRequestDto",
            "VerifyCareTaskRequestDto",
            "ResourceVerificationItemDto",
            "CareTaskActionResponseDto",
            "AttachmentDto"
        ];
        string[] expectedRequiredFields =
        [
            "careActionId",
            "adjustedRule",
            "reason",
            "effectiveDate",
            "rowVersion"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(hasUtf8Bom, Is.False, "openapi.json must not contain a UTF-8 BOM.");
            Assert.That(hasCr, Is.False, "openapi.json must use LF line endings (no CR bytes).");
            Assert.That(operationCount, Is.EqualTo(ExpectedMergedOperationCount),
                "openapi.json must declare the same operations as the merged oracle.");

            Assert.That(hasOverviewPath, Is.True);
            Assert.That(overviewPath.TryGetProperty("get", out var getOverviewOp), Is.True);
            Assert.That(getOverviewOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_GetSeasonalCarePlan"));

            Assert.That(hasAdjustmentsPath, Is.True);
            Assert.That(adjustmentsPath.TryGetProperty("post", out var postAdjustmentOp), Is.True);
            Assert.That(postAdjustmentOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_AdjustCarePlan"));
            Assert.That(adjustmentsPath.TryGetProperty("get", out var getAdjustmentsOp), Is.True);
            Assert.That(getAdjustmentsOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_GetCarePlanAdjustments"));

            Assert.That(hasStartPath, Is.True);
            Assert.That(startPath.TryGetProperty("post", out var postStartOp), Is.True);
            Assert.That(postStartOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Start"));

            Assert.That(hasCompletePath, Is.True);
            Assert.That(completePath.TryGetProperty("post", out var postCompleteOp), Is.True);
            Assert.That(postCompleteOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Complete"));

            Assert.That(hasReworkPath, Is.True);
            Assert.That(reworkPath.TryGetProperty("post", out var postReworkOp), Is.True);
            Assert.That(postReworkOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Rework"));

            Assert.That(hasVerifyPath, Is.True);
            Assert.That(verifyPath.TryGetProperty("post", out var postVerifyOp), Is.True);
            Assert.That(postVerifyOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Verify"));

            Assert.That(hasPhotosPath, Is.True);
            Assert.That(photosPath.TryGetProperty("post", out var postUploadPhotoOp), Is.True);
            Assert.That(postUploadPhotoOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_UploadPhoto"));
            Assert.That(postUploadPhotoOp.TryGetProperty("requestBody", out var uploadReqBody), Is.True);
            Assert.That(uploadReqBody.GetProperty("content").TryGetProperty("multipart/form-data", out _), Is.True);
            Assert.That(postUploadPhotoOp.TryGetProperty("parameters", out var uploadParams), Is.True);
            Assert.That(uploadParams.EnumerateArray().Any(p =>
                string.Equals(p.GetProperty("name").GetString(), "Idempotency-Key", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.GetProperty("in").GetString(), "header", StringComparison.OrdinalIgnoreCase)), Is.True);

            Assert.That(hasPhotoByIdPath, Is.True);
            Assert.That(photoByIdPath.TryGetProperty("get", out var getPhotoOp), Is.True);
            Assert.That(getPhotoOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_GetPhoto"));
            var getPhoto200Content = getPhotoOp.GetProperty("responses").GetProperty("200").GetProperty("content");
            Assert.That(getPhoto200Content.TryGetProperty("image/jpeg", out _), Is.True);
            Assert.That(getPhoto200Content.TryGetProperty("image/png", out _), Is.True);
            Assert.That(getPhoto200Content.TryGetProperty("image/webp", out _), Is.True);

            foreach (var schemaName in expectedSchemas)
            {
                Assert.That(schemas.TryGetProperty(schemaName, out _), Is.True,
                    $"openapi.json components.schemas must contain '{schemaName}'.");
            }

            var requestSchema = schemas.GetProperty("AdjustCarePlanRequestDto");
            var actualRequired = requestSchema.GetProperty("required")
                .EnumerateArray()
                .Select(e => e.GetString()!)
                .ToArray();
            Assert.That(actualRequired, Is.EquivalentTo(expectedRequiredFields));
        });
    }

    [Test]
    public void OpenApiDocument_ShouldContainOrchardLayoutEvolutionStep1PathsAndSchemas()
    {
        var openApiPath = ResolveOpenApiJsonPath();
        Assert.That(openApiPath, Is.Not.Null, "Could not locate src/Api/openapi.json from TestDirectory or CallerFilePath.");

        var bytes = File.ReadAllBytes(openApiPath!);
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var schemas = root.GetProperty("components").GetProperty("schemas");

        (string Path, string Method, string OperationId, string[] ProblemStatuses)[] expectedOps =
        [
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}", "delete", "PlantPositions_DeletePosition", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions", "delete", "PlantPositions_ClearRowPositions", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/relocate", "post", "Orchards_RelocateOrchard", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview", "post", "PlantingRows_PreviewAutoGenerateLayout", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate", "post", "PlantingRows_AutoGenerateLayout", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions", "post", "Orchards_CreateLayoutVersion", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions", "get", "Orchards_GetLayoutVersions", ["400", "401", "403", "404"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "get", "Orchards_GetLayoutVersionById", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "patch", "Orchards_UpdateLayoutVersion", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "delete", "Orchards_DeleteLayoutVersion", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version", "post", "PlantingRows_CopyLayoutFromVersion", ["400", "401", "403", "404", "409", "415"])
        ];

        string[] expectedSchemas =
        [
            "DeletePlantPositionResponseDto",
            "ClearRowPositionsResponseDto",
            "RelocateOrchardRequest",
            "RelocateOrchardResponseDto",
            "AutoGenerateZoneLayoutRequest",
            "AutoGenerateRowPreviewItemDto",
            "AutoGenerateZoneLayoutPreviewResponse",
            "AutoGenerateCreatedRowDto",
            "AutoGenerateZoneLayoutResponse",
            "CreateOrchardLayoutVersionRequest",
            "UpdateOrchardLayoutVersionRequest",
            "OrchardLayoutVersionSummaryDto",
            "OrchardLayoutVersionDetailDto",
            "VersionedZoneDetailDto",
            "VersionedSeasonSummaryDto",
            "VersionedRowDetailDto",
            "VersionedPositionDetailDto",
            "VersionedPlantSnapshotDto",
            "CopyZoneLayoutFromVersionRequest",
            "PlantPositionHistoryDto"
        ];

        Assert.Multiple(() =>
        {
            foreach (var (path, method, operationId, problemStatuses) in expectedOps)
            {
                Assert.That(paths.TryGetProperty(path, out var pathObj), Is.True, $"Missing path '{path}'.");
                Assert.That(pathObj.TryGetProperty(method, out var opObj), Is.True, $"Missing method '{method}' on '{path}'.");
                Assert.That(opObj.GetProperty("operationId").GetString(), Is.EqualTo(operationId));

                var responses = opObj.GetProperty("responses");
                foreach (var status in problemStatuses)
                {
                    Assert.That(responses.TryGetProperty(status, out var respObj), Is.True, $"Operation '{operationId}' missing status '{status}'.");
                    Assert.That(respObj.GetProperty("content").TryGetProperty(ProblemDetailsDefaults.ProblemJsonMediaType, out _), Is.True,
                        $"Operation '{operationId}' status '{status}' must use application/problem+json.");
                    Assert.That(respObj.TryGetProperty("x-error-codes", out var errCodes), Is.True,
                        $"Operation '{operationId}' status '{status}' must include x-error-codes.");
                    Assert.That(errCodes.GetArrayLength(), Is.GreaterThan(0),
                        $"Operation '{operationId}' status '{status}' x-error-codes must be non-empty.");
                }
            }

            foreach (var schemaName in expectedSchemas)
            {
                Assert.That(schemas.TryGetProperty(schemaName, out _), Is.True,
                    $"openapi.json components.schemas must contain '{schemaName}'.");
            }

            var autoGenSchema = schemas.GetProperty("AutoGenerateZoneLayoutRequest");
            var autoGenRequired = autoGenSchema.GetProperty("required")
                .EnumerateArray()
                .Select(e => e.GetString()!)
                .ToArray();
            Assert.That(autoGenRequired, Is.EquivalentTo(["directionMode", "rowSizingMode", "positionSizingMode"]));

            var marginProp = autoGenSchema.GetProperty("properties").GetProperty("boundaryMarginMeters");
            Assert.That(marginProp.TryGetProperty("default", out var marginDefault), Is.True,
                "AutoGenerateZoneLayoutRequest.boundaryMarginMeters must declare default 1.5.");
            Assert.That(marginDefault.GetDouble(), Is.EqualTo(1.5));

            var historyProps = schemas.GetProperty("PlantPositionHistoryDto").GetProperty("properties");
            Assert.That(historyProps.TryGetProperty("isPositionDeleted", out _), Is.True,
                "PlantPositionHistoryDto must expose isPositionDeleted.");
        });
    }

    [Test]
    public void TransformerOutput_MustSynthesize415AndInjectExtensions()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Auth_Login",
            RequestBody = new OpenApiRequestBody()
        };

        OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

        // 1. Verify 415 response synthesis with ProblemDetails schema
        Assert.That(operation.Responses, Is.Not.Null, "Operation Responses must not be null.");
        Assert.That(operation.Responses!.ContainsKey("415"), Is.True, "Transformer must synthesize status 415 for request body operations.");
        var response415 = (OpenApiResponse)operation.Responses["415"];
        Assert.That(response415.Content, Is.Not.Null, "Response 415 Content must not be null.");
        Assert.That(response415.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType415), Is.True,
            "Response 415 must contain application/problem+json media type.");
        Assert.That(mediaType415!.Schema, Is.Not.Null);
        Assert.That(mediaType415.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType415.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        // Verify 415 Markdown description matches transformer contract (default status description + Possible Error Codes + conditions)
        Assert.That(response415.Description, Does.StartWith("Unsupported Media Type. Request body content type not supported."));
        Assert.That(response415.Description, Does.Contain("**Possible Error Codes:**"));
        Assert.That(response415.Description, Does.Contain("- `Common.UnsupportedMediaType` (location: `errorCode`): Request Content-Type is not supported by the endpoint."));
        Assert.That(response415.Description, Does.Contain("Conditions: Request payload Content-Type is missing or not supported (e.g. non-JSON body sent to JSON endpoint)."));

        // Verify 415 extensions
        Assert.That(response415.Extensions, Is.Not.Null);
        Assert.That(response415.Extensions!.TryGetValue("x-error-codes", out var extCodes415), Is.True);
        Assert.That(response415.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles415), Is.True);

        var codesNode415 = ((JsonNodeExtension)extCodes415!).Node;
        var serializedCodes415 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes415, Has.Count.EqualTo(1));
        Assert.That(serializedCodes415[0].Code, Is.EqualTo("Common.UnsupportedMediaType"));
        Assert.That(serializedCodes415[0].Location, Is.EqualTo("errorCode"));
        Assert.That(serializedCodes415[0].Source, Is.EqualTo("profile"));

        var profilesNode415 = ((JsonNodeExtension)extProfiles415!).Node;
        var serializedProfiles415 = JsonSerializer.Deserialize<List<string>>(profilesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles415, Is.EquivalentTo(_expectedContentNegotiationProfile));

        // 2. Verify 400 response has extensions and error codes
        Assert.That(operation.Responses!.ContainsKey("400"), Is.True);
        var response400 = (OpenApiResponse)operation.Responses["400"];
        Assert.That(response400.Content, Is.Not.Null, "Response 400 Content must not be null.");
        Assert.That(response400.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType400), Is.True);
        Assert.That(mediaType400!.Schema, Is.Not.Null);
        Assert.That(mediaType400.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType400.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        Assert.That(response400.Description, Does.StartWith("Bad Request. Request validation or model binding failed."));
        Assert.That(response400.Description, Does.Contain("**Possible Error Codes:**"));

        // Verify deterministic LF newline formatting without carriage return
        Assert.That(response415.Description, Does.Not.Contain("\r"), "Response 415 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response400.Description, Does.Not.Contain("\r"), "Response 400 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response415.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 415 Description must format sections with LF line endings.");
        Assert.That(response400.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 400 Description must format sections with LF line endings.");

        Assert.That(response400.Extensions, Is.Not.Null);
        Assert.That(response400.Extensions!.ContainsKey("x-error-codes"), Is.True);
        Assert.That(response400.Extensions!.ContainsKey("x-applied-profiles"), Is.True);

        var codesNode400 = ((JsonNodeExtension)response400.Extensions!["x-error-codes"]!).Node;
        var serializedCodes400 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes400.Any(c => c.Code == UserValidationCodes.IdentifierRequired), Is.True);

        var profilesNode400 = ((JsonNodeExtension)response400.Extensions!["x-applied-profiles"]!).Node;
        var serializedProfiles400 = JsonSerializer.Deserialize<List<string>>(profilesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles400, Does.Contain("common-model-binding-body"));
        Assert.That(serializedProfiles400, Does.Contain("common-validation-behaviour"));
    }

    [Test]
    public void TransformerOutput_AllRenderedDescriptions_MustUseDeterministicLfNewline_AcrossPlatforms()
    {
        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var cad = _discoveredActionDescriptors.First(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId,
                RequestBody = spec.HasRequestBody ? new OpenApiRequestBody() : null
            };

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

            Assert.That(operation.Responses, Is.Not.Null, $"Responses for operation '{opId}' must not be null.");
            foreach (var (statusCode, resp) in operation.Responses!)
            {
                if (resp is OpenApiResponse apiResponse && !string.IsNullOrEmpty(apiResponse.Description))
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(apiResponse.Description, Does.Not.Contain("\r"),
                            $"Operation '{opId}' status '{statusCode}' description must use strictly LF newline without carriage return.");

                        if (apiResponse.Description.Contains("**Possible Error Codes:**", StringComparison.Ordinal))
                        {
                            Assert.That(apiResponse.Description, Does.Contain("\n\n**Possible Error Codes:**\n"),
                                $"Operation '{opId}' status '{statusCode}' description must separate header with LF newlines.");
                        }
                    });
                }
            }
        }
    }

    [Test]
    public void TransformerOutput_WhenOperationIdNullOrEmpty_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var opNull = new OpenApiOperation { OperationId = null };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opNull, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is null.");

        var opEmpty = new OpenApiOperation { OperationId = string.Empty };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opEmpty, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is empty.");
    }

    [Test]
    public void TransformerOutput_WhenOperationIdMismatched_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Wrong_OperationId"
        };

        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId does not match registry.");
    }

    [Test]
    public void TransformerOutput_WhenActionNameMismatched_MustThrow()
    {
        var realCad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var cad = new ControllerActionDescriptor
        {
            ControllerTypeInfo = realCad.ControllerTypeInfo,
            ControllerName = realCad.ControllerName,
            ActionName = "DifferentActionName",
            MethodInfo = realCad.MethodInfo
        };

        var operation = new OpenApiOperation { OperationId = "Auth_Login" };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when ControllerActionDescriptor.ActionName does not match registry.");
    }

    // Bidirectional Verification Gate (R1 & F3)
    internal static void VerifyRegistryAgainstOracle(
        IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> actualMappings,
        Dictionary<string, ExpectedOperationSpec> expectedMatrix)
    {
        var profiles = OpenApiCommonProfiles.GetProfiles();

        // 1. Check operation count and bidirectional existence
        Assert.That(actualMappings, Has.Count.EqualTo(expectedMatrix.Count),
            $"Operation count mismatch. Expected {expectedMatrix.Count}, got {actualMappings.Count}.");

        var actualOpIds = actualMappings.Values.Select(m => m.ExpectedOperationId).ToList();
        var expectedOpIds = expectedMatrix.Keys.ToList();
        Assert.That(actualOpIds, Is.EquivalentTo(expectedOpIds),
            "ExpectedOperationId set in registry does not match authoritative oracle.");

        foreach (var (opId, spec) in expectedMatrix)
        {
            Assert.That(actualMappings.TryGetValue((spec.ControllerType, spec.ActionMethodName), out var mapping), Is.True,
                $"Mapping for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}) must be present.");

            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for '{opId}'. Expected '{spec.OperationId}', got '{mapping.ExpectedOperationId}'.");

            // 2. Exact profile set equivalence (two-way: no missing, no extra)
            Assert.That(mapping.AppliedProfiles, Is.EquivalentTo(spec.Profiles),
                $"Profiles for operation '{opId}' mismatch.");

            // 3. Exact status codes equivalence (two-way: no missing, no extra)
            var actualStatuses = mapping.ExplicitErrors.Select(e => e.StatusCode)
                .Concat(mapping.AppliedProfiles
                    .Where(profiles.ContainsKey)
                    .Select(p => profiles[p].HttpStatus)
                    .Where(s => s.HasValue)
                    .Select(s => s!.Value))
                .Distinct()
                .ToList();

            var expectedStatuses = spec.StatusErrors.Keys.ToList();
            Assert.That(actualStatuses, Is.EquivalentTo(expectedStatuses),
                $"Status codes for operation '{opId}' mismatch.");

            // 4. Exact (Code, Location) pairs equivalence per status (two-way: no missing, no extra)
            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var effectiveActual = ResolveEffectiveErrors(mapping, profiles, statusCode);
                Assert.That(effectiveActual, Is.EquivalentTo(expectedErrors),
                    $"Operation '{opId}' status {statusCode} (Code, Location) tuples mismatch in registry.");
            }

            // 5. Direct Transformer Output Verification (Two-way check on actual serialized extensions & responses)
            var cad = _discoveredActionDescriptors.FirstOrDefault(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);
            Assert.That(cad, Is.Not.Null,
                $"Missing MVC controller action descriptor for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}).");

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId
            };
            if (spec.HasRequestBody)
            {
                operation.RequestBody = new OpenApiRequestBody();
            }

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null, explicitMapping: mapping);

            // Verify transformer output status codes match expected statuses
            Assert.That(operation.Responses, Is.Not.Null,
                $"Transformer output missing Responses for operation '{opId}'.");
            var outputStatuses = operation.Responses!.Keys
                .Where(k => int.TryParse(k, out _))
                .Select(int.Parse)
                .ToList();

            Assert.That(outputStatuses, Is.EquivalentTo(expectedStatuses),
                $"Transformer output status codes for operation '{opId}' mismatch.");

            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var statusKey = statusCode.ToString(CultureInfo.InvariantCulture);
                Assert.That(operation.Responses!.TryGetValue(statusKey, out var respBase), Is.True,
                    $"Transformer output missing response {statusCode} for operation '{opId}'.");

                var resp = (OpenApiResponse)respBase!;
                Assert.That(resp.Extensions, Is.Not.Null,
                    $"Transformer output response {statusCode} for operation '{opId}' missing extensions.");

                // Verify output x-error-codes tuples
                Assert.That(resp.Extensions!.TryGetValue("x-error-codes", out var extCodes), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-error-codes.");
                var codesNode = ((JsonNodeExtension)extCodes!).Node;
                var outputCodeItems = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode!.ToJsonString(), _serializerOptions)!;
                var outputTuples = outputCodeItems.Select(c => (c.Code, c.Location)).ToList();
                Assert.That(outputTuples, Is.EquivalentTo(expectedErrors),
                    $"Transformer output x-error-codes tuples for operation '{opId}' status {statusCode} mismatch.");

                // Verify output x-applied-profiles
                Assert.That(resp.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-applied-profiles.");
                var profilesNode = ((JsonNodeExtension)extProfiles!).Node;
                var outputProfiles = JsonSerializer.Deserialize<List<string>>(profilesNode!.ToJsonString(), _serializerOptions)!;
                var expectedProfilesForStatus = spec.Profiles
                    .Where(pName => profiles.TryGetValue(pName, out var p) && (p.HttpStatus == statusCode || p.Codes.Any(c => c.DefaultHttpStatus == statusCode)))
                    .Distinct()
                    .ToList();
                Assert.That(outputProfiles, Is.EquivalentTo(expectedProfilesForStatus),
                    $"Transformer output x-applied-profiles for operation '{opId}' status {statusCode} mismatch.");
            }
        }
    }

    // Negative Fixtures for Gate Sensitivity (plan lines 563-566) - all invoking the shared bidirectional gate
    [Test]
    public void GateSensitivity_WhenMappingMissingCode_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: omit UserValidationCodes.IdentifierRequired ("User.Identifier.Required") from Auth_Login 400
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.IdentifierRequired)
            {
                continue;
            }
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Identifier.Required is missing from Auth_Login status 400.");
    }

    [Test]
    public void GateSensitivity_WhenStatusCodeWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var def = new OperationMappingDefinition(typeof(AccountController), nameof(AccountController.GetMyProfileAsync), "Account_GetMyProfile");
        def.ApplyProfile("common-auth-challenge");
        // Mutate: Corrupt status code: User.NotFound under 400 instead of 404 on Account_GetMyProfile (plan line 564)
        def.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, string.Empty);
        mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an error code is mapped to the wrong status code.");
    }

    [Test]
    public void GateSensitivity_WhenLocationWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: change location of User.Password.Required from ValidationErrorItem to ErrorCode (plan line 565)
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.PasswordRequired)
            {
                def.AddOperationError(err.StatusCode, err.Code, ErrorPayloadLocation.ErrorCode, err.Conditions);
            }
            else
            {
                def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Password.Required has the wrong payload location.");
    }

    [Test]
    public void GateSensitivity_WhenProfileMissing_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginMapping = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginMapping.ControllerType, loginMapping.ActionMethodName, loginMapping.ExpectedOperationId);
        // Mutate: Omit common-content-negotiation profile from Auth_Login 415
        def.ApplyProfile("common-model-binding-body");
        def.ApplyProfile("common-validation-behaviour");
        def.ApplyProfile("common-rate-limiting");
        def.ApplyProfile("common-uow-concurrency");
        foreach (var err in loginMapping.ExplicitErrors)
        {
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when common-content-negotiation profile is omitted from Auth_Login.");
    }

    [Test]
    public void GateSensitivity_WhenExtraProfileAdded_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var profileMapping = mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))];
        profileMapping.ApplyProfile("common-rate-limiting"); // Extra unexpected profile!

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an unexpected profile is added.");
    }

    private static IEnumerable<TestCaseData> MasterDataMutations => _authoritativeExpectedErrorMatrix.Values
        .Where(spec => spec.ControllerType == typeof(FruitTypesController)
            || spec.ControllerType == typeof(VarietiesController)
            || spec.ControllerType == typeof(UnitsController)
            || spec.ControllerType == typeof(MemberOrchardsController))
        .SelectMany(spec => _masterDataMutationKinds
            .Select(mutation => new TestCaseData(spec.OperationId, mutation)));

    [TestCaseSource(nameof(MasterDataMutations))]
    public void GateSensitivity_WhenMasterDataMappingChanged_MustFail(string operationId, string mutation)
    {
        var spec = _authoritativeExpectedErrorMatrix[operationId];
        var key = (spec.ControllerType, spec.ActionMethodName);
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var original = mutated[key];
        var target = original.ExplicitErrors.First(error => error.StatusCode == StatusCodes.Status400BadRequest);
        var replacement = new OperationMappingDefinition(
            original.ControllerType, original.ActionMethodName, original.ExpectedOperationId);

        foreach (var profile in original.AppliedProfiles)
        {
            if (mutation != "missing-profile" || profile != "common-auth-challenge")
            {
                replacement.ApplyProfile(profile);
            }
        }

        foreach (var error in original.ExplicitErrors)
        {
            if (error == target && mutation == "missing-code")
            {
                continue;
            }

            var status = error == target && mutation == "wrong-status"
                ? StatusCodes.Status409Conflict
                : error.StatusCode;
            var location = error == target && mutation == "wrong-location"
                ? ErrorPayloadLocation.ErrorCode
                : error.Location;
            replacement.AddOperationError(status, error.Code, location, error.Conditions);
        }

        mutated[key] = replacement;
        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            $"Gate must reject mutation '{mutation}' for operation '{operationId}'.");
    }

    private static List<(string Code, string Location)> ResolveEffectiveErrors(
        OperationMappingDefinition mapping,
        Dictionary<string, ErrorCatalogProfileEntry> profiles,
        int statusCode)
    {
        var candidateCodes = new Dictionary<(string Code, string Location), (string Code, string Location)>();

        foreach (var pName in mapping.AppliedProfiles)
        {
            if (profiles.TryGetValue(pName, out var p))
            {
                var profileMatchesStatus = p.HttpStatus == statusCode;
                foreach (var c in p.Codes)
                {
                    if (profileMatchesStatus || c.DefaultHttpStatus == statusCode)
                    {
                        candidateCodes[(c.Code, c.Location)] = (c.Code, c.Location);
                    }
                }
            }
        }

        foreach (var err in mapping.ExplicitErrors)
        {
            if (err.StatusCode == statusCode)
            {
                var loc = OpenApiErrorCatalogDiscovery.FormatLocation(err.Location);
                candidateCodes[(err.Code, loc)] = (err.Code, loc);
            }
        }

        return candidateCodes.Values
            .OrderBy(x => x.Code, StringComparer.Ordinal)
            .ThenBy(x => x.Location, StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<(Type, string), OperationMappingDefinition> CloneRegistry(OpenApiErrorMappingRegistry registry)
    {
        var copy = new Dictionary<(Type, string), OperationMappingDefinition>();
        foreach (var (k, v) in registry.Mappings)
        {
            var clone = new OperationMappingDefinition(v.ControllerType, v.ActionMethodName, v.ExpectedOperationId);
            foreach (var p in v.AppliedProfiles)
            {
                clone.ApplyProfile(p);
            }
            foreach (var err in v.ExplicitErrors)
            {
                clone.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
            copy[k] = clone;
        }
        return copy;
    }

    internal sealed class ExpectedOperationSpec
    {
        public required Type ControllerType { get; init; }
        public required string ActionMethodName { get; init; }
        public required string OperationId { get; init; }
        public required bool HasRequestBody { get; init; }
        public required List<string> Profiles { get; init; }
        public required Dictionary<int, List<(string Code, string Location)>> StatusErrors { get; init; }
    }
}
