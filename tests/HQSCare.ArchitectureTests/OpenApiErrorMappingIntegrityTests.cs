using System.Globalization;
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
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly string[] _expectedContentNegotiationProfile = ["common-content-negotiation"];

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
                    ("FruitType.Code.Required", "validationErrorItem"),
                    ("FruitType.Code.TooLong", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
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
                    ("FruitType.CodeAlreadyExists", "errorCode"),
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
                    ("Variety.Code.Required", "validationErrorItem"),
                    ("Variety.Code.TooLong", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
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
                    ("Variety.CodeAlreadyExists", "errorCode"),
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
                    ("MemberOrchard.OrchardCode.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardCode.TooLong", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.Required", "validationErrorItem"),
                    ("MemberOrchard.OrchardName.TooLong", "validationErrorItem"),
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
                    ("MemberOrchard.CodeAlreadyExists", "errorCode"),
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
                    ("Common.ConcurrencyConflict", "errorCode")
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
                    ("Zone.ZoneCode.Required", "validationErrorItem"),
                    ("Zone.ZoneCode.TooLong", "validationErrorItem"),
                    ("Zone.ZoneName.Required", "validationErrorItem"),
                    ("Zone.ZoneName.TooLong", "validationErrorItem"),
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
                    (CropSeasonErrors.ActiveSeasonAlreadyExists.Code, "errorCode")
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
                    (CropSeasonErrors.CarePlanAlreadyApplied.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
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
                    ("PlantingRow.RowCode.Required", "validationErrorItem"),
                    ("PlantingRow.RowCode.TooLong", "validationErrorItem"),
                    ("PlantingRow.RowName.Required", "validationErrorItem"),
                    ("PlantingRow.RowName.TooLong", "validationErrorItem"),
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
                    ("PlantingRow.RowCodeAlreadyExists", "errorCode"),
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
                    ("Common.ConcurrencyConflict", "errorCode")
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
                    ("OrchardMap.ObjectTypes.InvalidValue", "validationErrorItem")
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
                    (VarietyLifecycleValidationCodes.StagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurrenceInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurringRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.OneTimeRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultInventoryItemIdInvalid, "validationErrorItem")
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
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode, "errorCode"),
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
                    (VarietyLifecycleValidationCodes.EffectiveDateRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RowVersionRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RowVersionInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.StageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStagesElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.SeasonalStageNameTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsNotNull, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareActionsElementRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.CareTypeTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurrenceInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.RecurringRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.OneTimeRuleInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityInvalid, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DefaultInventoryItemIdInvalid, "validationErrorItem"),
                    (VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode, "errorCode")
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
                    (InventoryItemErrors.NotFoundCode, "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode, "errorCode")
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
                    ("InventoryItem.PurchasePackage.TooLong", "validationErrorItem"),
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
                    ("InventoryItem.StockUnitInactive", "errorCode")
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
                    ("InventoryItem.StockUnitInactive", "errorCode")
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
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem")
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
                    ("InputProduct.ActiveIngredient.TooLong", "validationErrorItem")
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
                    ("InventoryItem.Status.InvalidValue", "validationErrorItem")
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
                    ("InventoryItem.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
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
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.InputProductInactive", "errorCode"),
                    ("InventoryItem.ProductAlreadyMapped", "errorCode")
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
                    ("InventoryItem.PurchasePackage.TooLong", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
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
                    ("InventoryItem.ProductAlreadyMapped", "errorCode")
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
                    ("InventoryItem.AlreadyRetired", "errorCode")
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
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidConversionFactor", "errorCode"),
                    ("InventoryItem.InvalidReceiptPrice", "errorCode"),
                    ("InventoryItem.ReceiptValueOutOfRange", "errorCode")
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
                    (CareTaskErrors.CropSeasonNotActive.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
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
                    ("HarvestRecord.MeasurementUnitInactive", "errorCode")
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
            ControllerType = typeof(ContractDocumentUploadsController), ActionMethodName = nameof(ContractDocumentUploadsController.UploadAsync), OperationId = "ContractDocumentUploads_Upload", HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Attachment.InvalidUploadPurpose", "errorCode"), ("Attachment.InvalidFileContent", "errorCode"), ("Attachment.UnsupportedFileType", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [413] = [("Storage.PayloadTooLarge", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["ContractDocumentUploads_GetReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractDocumentUploadsController), ActionMethodName = nameof(ContractDocumentUploadsController.GetReceiptAsync), OperationId = "ContractDocumentUploads_GetReceipt", HasRequestBody = false,
            Profiles = ["common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("Attachment.UploadNotFound", "errorCode")]
            }
        },
        ["SupplementaryRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController), ActionMethodName = nameof(SupplementaryRequestsController.CreateAsync), OperationId = "SupplementaryRequests_Create", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem"), ("SupplementaryRequest.Field.InvalidValue", "validationErrorItem"),
                    ("SupplementaryRequest.QuantityExceedsRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode"), ("MemberOrchard.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplementaryRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController), ActionMethodName = nameof(SupplementaryRequestsController.GetByIdAsync), OperationId = "SupplementaryRequests_GetById", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("SupplementaryRequest.NotFound", "errorCode")]
            }
        },
        ["SupplementaryRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController), ActionMethodName = nameof(SupplementaryRequestsController.GetPagedAsync), OperationId = "SupplementaryRequests_GetPaged", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["DeliveryLots_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.CreateAsync), OperationId = "DeliveryLots_Create", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"),
                    ("DeliveryLot.CropSeasonVarietyMismatch", "errorCode"), ("DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota", "errorCode"),
                    ("DeliveryLot.OrchardNotEligibleForDelivery", "errorCode"), ("DeliveryLot.SupplementaryRequestMismatch", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("MemberOrchard.NotFound", "errorCode"), ("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["DeliveryLots_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.GetByIdAsync), OperationId = "DeliveryLots_GetById", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("DeliveryLot.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")]
            }
        },
        ["DeliveryLots_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.GetPagedAsync), OperationId = "DeliveryLots_GetPaged", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["DeliveryLots_Inspect"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(DeliveryLotsController), ActionMethodName = nameof(DeliveryLotsController.InspectAsync), OperationId = "DeliveryLots_Inspect", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("DeliveryLot.Field.Required", "validationErrorItem"), ("DeliveryLot.Field.InvalidValue", "validationErrorItem"), ("DeliveryLot.InvalidStatusForInspection", "errorCode"),
                    ("DeliveryLot.QualityResultRequired", "errorCode"), ("DeliveryLot.MassConservationViolation", "errorCode"), ("DeliveryLot.RejectionReasonRequired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("DeliveryLot.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Allocations_Apply"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController), ActionMethodName = nameof(AllocationsController.ApplyAsync), OperationId = "Allocations_Apply", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"),
                    ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem"), ("ContractAllocation.Apply.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"),
                    ("ContractAllocation.SnapshotStale", "errorCode"), ("ContractAllocation.ConfirmationRequired", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Allocations_Preview"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(AllocationsController), ActionMethodName = nameof(AllocationsController.PreviewAsync), OperationId = "Allocations_Preview", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"), ("ContractAllocation.Pairs.Required", "validationErrorItem"), ("ContractAllocation.Pairs.InvalidValue", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("ContractAllocation.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["ContractCommitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController), ActionMethodName = nameof(ContractCommitmentsController.GetPagedAsync), OperationId = "ContractCommitments_GetPaged", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["ContractCommitments_GetSummary"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(ContractCommitmentsController), ActionMethodName = nameof(ContractCommitmentsController.GetSummaryAsync), OperationId = "ContractCommitments_GetSummary", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["Commitments_Revise"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController), ActionMethodName = nameof(CommitmentsController.ReviseAsync), OperationId = "Commitments_Revise", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Withdraw"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController), ActionMethodName = nameof(CommitmentsController.WithdrawAsync), OperationId = "Commitments_Withdraw", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem"),
                    ("OutputCommitment.RowVersion.Required", "validationErrorItem"), ("OutputCommitment.Update.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.AlreadyWithdrawn", "errorCode"), ("OutputCommitment.ResponseDeadlineExpired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_Submit"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController), ActionMethodName = nameof(CommitmentsController.SubmitAsync),
            OperationId = "Commitments_Submit", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.Items.Required", "validationErrorItem"), ("OutputCommitment.Items.InvalidValue", "validationErrorItem"),
                    ("OutputCommitment.ResponseDeadlineExpired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode"), ("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputCommitment.AlreadyCommitted", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["Commitments_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController), ActionMethodName = nameof(CommitmentsController.GetByIdAsync),
            OperationId = "Commitments_GetById", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"), ("OutputCommitment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode"), ("OutputCommitment.NotFound", "errorCode")]
            }
        },
        ["Commitments_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CommitmentsController), ActionMethodName = nameof(CommitmentsController.GetPagedAsync),
            OperationId = "Commitments_GetPaged", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("OutputCommitment.SupplyRequestItemId.Required", "validationErrorItem"), ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
        ["SupplyRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.CreateAsync),
            OperationId = "SupplyRequests_Create", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RequestCode.Required", "validationErrorItem"), ("OrchardSupplyRequest.RequestCode.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.Notes.TooLong", "validationErrorItem"), ("OrchardSupplyRequest.Items.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"), ("SupplyRequestItem.ResponseDeadline.ExceedsDelivery", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Common.UniqueConstraintViolation", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.UpdateAsync),
            OperationId = "SupplyRequests_Update", HasRequestBody = true,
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
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_Publish"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.PublishAsync),
            OperationId = "SupplyRequests_Publish", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode"), ("OrchardSupplyRequest.ResponseDeadlineExpired", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["SupplyRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.GetByIdAsync),
            OperationId = "SupplyRequests_GetById", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")]
            }
        },
        ["SupplyRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.GetPagedAsync),
            OperationId = "SupplyRequests_GetPaged", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OrchardSupplyRequest.Status.InvalidValue", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["OutputContracts_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CreateAsync),
            OperationId = "OutputContracts_Create", HasRequestBody = true,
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
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("FruitType.NotFound", "errorCode"), ("Unit.NotFound", "errorCode"), ("Variety.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.CodeAlreadyExists", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.GetByIdAsync),
            OperationId = "OutputContracts_GetById", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OutputContracts_Complete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.CompleteAsync),
            OperationId = "OutputContracts_Complete", HasRequestBody = true,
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
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode"), ("Attachment.UploadNotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("Attachment.UploadConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
        ["OutputContracts_GetAttachments"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.GetAttachmentsAsync),
            OperationId = "OutputContracts_GetAttachments", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OutputContract.NotFound", "errorCode")]
            }
        },
        ["OutputContracts_GetAttachmentContent"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OutputContractsController), ActionMethodName = nameof(OutputContractsController.GetAttachmentContentAsync),
            OperationId = "OutputContracts_GetAttachmentContent", HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("Attachment.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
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

        Assert.That(_authoritativeExpectedErrorMatrix, Has.Count.EqualTo(186), "The reviewed oracle must contain exactly 186 operations (140 develop + 4 UC007-009 + 31 FE-02 + 11 FE-06).");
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

        Assert.That(bodyOps, Has.Count.EqualTo(93), "Exactly 93 operations must have a request body (71 develop + 4 UC007-009 + 13 FE-02 + 5 FE-06).");

        foreach (var (opId, spec) in bodyOps)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName)!;
            Assert.That(mapping.AppliedProfiles, Does.Contain("common-content-negotiation"),
                $"Body operation '{opId}' must include 'common-content-negotiation' profile.");

            Assert.That(spec.StatusErrors.ContainsKey(415), Is.True,
                $"Body operation '{opId}' must declare status 415 in authoritative oracle.");
        }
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
