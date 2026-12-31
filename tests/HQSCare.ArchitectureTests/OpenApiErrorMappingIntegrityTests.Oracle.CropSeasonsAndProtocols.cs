using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.SeasonProductionSummaries.Validation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateCropSeasonsAndProtocolsOracle()
    {
        var expected = CreateCropSeasonsAndProtocolsBaseline();
        var create = expected["VarietyLifecycles_Create"].StatusErrors;
        var update = expected["VarietyLifecycles_Update"].StatusErrors;
        create[400].AddRange(
        [
            (VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid, "validationErrorItem"),
            (VarietyLifecycleErrors.InvalidEffectiveRange.Code, "errorCode"),
            (VarietyLifecycleErrors.ChangeSummaryRequiredCode, "errorCode"),
        ]);
        create[409].AddRange(
        [
            (VarietyLifecycleErrors.ImpactChanged.Code, "errorCode"),
            (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode"),
        ]);
        update[400].AddRange(
        [
            (VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid, "validationErrorItem"),
            (VarietyLifecycleErrors.InvalidEffectiveRange.Code, "errorCode"),
        ]);
        update[404].Add((VarietyErrors.NotFoundCode, "errorCode"));
        update[409].AddRange(
        [
            (VarietyLifecycleErrors.ImpactChanged.Code, "errorCode"),
            (VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode, "errorCode"),
        ]);
        expected["VarietyLifecycles_AcknowledgeAdoption"].StatusErrors[409]
            .Add((CropSeasonErrors.ProtocolScopeExcluded.Code, "errorCode"));

        expected.Add("VarietyLifecycles_Preview", new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.PreviewAsync),
            OperationId = "VarietyLifecycles_Preview",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] = [.. create[400].Union(update[400]), (VarietyLifecycleValidationCodes.PreviewProposalRequired, "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [.. create[404].Union(update[404])],
                [409] =
                [
                    (MemberOrchardErrors.OrchardInactive.Code, "errorCode"),
                    (VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode, "errorCode"),
                    (CropSeasonErrors.PhiShorteningForbidden.Code, "errorCode"),
                    (CropSeasonErrors.PhiEvidenceInsufficient.Code, "errorCode"),
                    (CommonErrors.ConcurrencyConflict.Code, "errorCode"),
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")],
            }
        });
        return expected;
    }

    private static Dictionary<string, ExpectedOperationSpec> CreateCropSeasonsAndProtocolsBaseline() => new()
    {
        ["CropSeasons_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.UpdateAsync),
            OperationId = "CropSeasons_Update",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-uow-unique-constraint", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("CropSeason.BaselineLifecycleId.Required", "validationErrorItem"),
                    ("CropSeason.CurrentLifecycleStageId.Required", "validationErrorItem"),
                    ("CropSeason.Id.Required", "validationErrorItem"),
                    ("CropSeason.InitialSeasonalStageId.Required", "validationErrorItem"),
                    ("CropSeason.InitialSeasonalStageMismatch", "errorCode"),
                    ("CropSeason.InvalidDates", "errorCode"),
                    ("CropSeason.LifecycleStageNotFound", "errorCode"),
                    ("CropSeason.NoActivePlantsInZone", "errorCode"),
                    ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CropSeason.SeasonNameRequired", "errorCode"),
                    ("CropSeason.SeasonNameTooLong", "errorCode"),
                    ("CropSeason.SeasonNotActive", "errorCode"),
                    ("CropSeason.StartDate.Required", "validationErrorItem"),
                    ("CropSeason.VarietyId.Required", "validationErrorItem"),
                    ("CropSeason.VarietyMismatch", "errorCode"),
                    ("CropSeason.ZoneId.Required", "validationErrorItem")
                ],
                [401] =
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
                    ("VarietyLifecycle.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("CropSeason.ActiveSeasonAlreadyExists", "errorCode"),
                    ("CropSeason.EditFieldsLocked", "errorCode"),
                    ("CropSeason.ProtocolNotPublished", "errorCode"),
                    ("CropSeason.ProtocolScopeExcluded", "errorCode"),
                    (CropSeasonErrors.ProtocolNotEffective.Code, "errorCode"),
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["CropSeasons_Rename"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.RenameAsync),
            OperationId = "CropSeasons_Rename",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("CropSeason.Id.Required", "validationErrorItem"),
                    ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CropSeason.RowVersion.Required", "validationErrorItem"),
                    ("CropSeason.SeasonName.Required", "validationErrorItem"),
                    ("CropSeason.SeasonName.TooLong", "validationErrorItem"),
                    ("CropSeason.SeasonNameRequired", "errorCode"),
                    ("CropSeason.SeasonNameTooLong", "errorCode"),
                    ("CropSeason.SeasonNotActive", "errorCode")
                ],
                [401] =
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
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["CropSeasons_Close"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.CloseAsync),
            OperationId = "CropSeasons_Close",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-uow-unique-constraint", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("CropSeason.Id.Required", "validationErrorItem"),
                    ("CropSeason.InvalidDates", "errorCode"),
                    ("CropSeason.ReviewDate.Required", "validationErrorItem"),
                    ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CropSeason.RowVersion.Required", "validationErrorItem"),
                    ("CropSeason.SeasonNotActive", "errorCode"),
                    ("CropSeason.UnfinishedTasksRemain", "errorCode")
                ],
                [401] =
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
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("CropSeason.UnresolvedMandatoryObligations", "errorCode"),
                    ("Zone.MapReadLimitExceeded", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["CropSeasons_Cancel"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.CancelAsync),
            OperationId = "CropSeasons_Cancel",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-uow-unique-constraint", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("CropSeason.Id.Required", "validationErrorItem"),
                    ("CropSeason.Reason.Invalid", "validationErrorItem"),
                    ("CropSeason.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("CropSeason.SeasonNotActive", "errorCode")
                ],
                [401] =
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
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("CropSeason.CancelDependenciesExist", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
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
                    (CropSeasonErrors.ProtocolNotEffective.Code, "errorCode"),
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode"),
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
                    (CropSeasonErrors.CarePlanDateOutOfRange.Code, "errorCode"),
                    (CropSeasonErrors.NoActivePlantsInZone.Code, "errorCode"),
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
                    (CropSeasonErrors.ProtocolNotEffective.Code, "errorCode"),
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode"),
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
                    (CropSeasonErrors.CarePlanDateOutOfRange.Code, "errorCode"),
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
                    (CropSeasonErrors.CarePlanOccurrenceDateOutOfRange.Code, "errorCode"),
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

        ["VarietyLifecycles_Extend"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.ExtendAsync),
            OperationId = "VarietyLifecycles_Extend",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("VarietyLifecycle.Id.Required", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.ReasonTooLong, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId, "validationErrorItem"),
                    (VarietyLifecycleErrors.ChangeSummaryRequiredCode, "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("VarietyLifecycle.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    (VarietyLifecycleErrors.ImpactChanged.Code, "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["CropSeasons_TechnicalOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropSeasonsController),
            ActionMethodName = nameof(CropSeasonsController.TechnicalOptionsAsync),
            OperationId = "CropSeasons_TechnicalOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    (CropSeasonValidationCodes.MemberOrchardIdRequired, "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["VarietyLifecycles_DeleteDraft"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.DeleteDraftAsync),
            OperationId = "VarietyLifecycles_DeleteDraft",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("VarietyLifecycle.Id.Required", "validationErrorItem"),
                    ("VarietyLifecycle.RowVersion.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("VarietyLifecycle.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("VarietyLifecycle.DraftDeletionNotAllowed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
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
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode"),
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
                ],
                [409] =
                [
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode")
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
                    (CommonValidationCodes.PageSizeOutOfRange, "validationErrorItem"),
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
                ],
                [409] =
                [
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode")
                ]
            }
        },

        ["VarietyLifecycles_GetWriteMode"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetWriteModeAsync),
            OperationId = "VarietyLifecycles_GetWriteMode",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("VarietyLifecycle.VarietyId.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
            }
        },

        ["VarietyLifecycles_GetVersions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietyLifecyclesController),
            ActionMethodName = nameof(VarietyLifecyclesController.GetVersionsAsync),
            OperationId = "VarietyLifecycles_GetVersions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.IdRequired, "validationErrorItem"),
                    (VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid, "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem")
                ],
                [401] =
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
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
                    ("CropSeason.CarePlanDateOutOfRange", "errorCode"),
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
                    (VarietyLifecycleErrors.AdoptionSupersededCode, "errorCode"),
                    (CropSeasonErrors.ProtocolNotEffective.Code, "errorCode"),
                    (VarietyLifecycleErrors.ScopeConflict.Code, "errorCode")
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
                    (CropSeasonErrors.CarePlanOccurrenceDateOutOfRange.Code, "errorCode"),
                    (CropSeasonErrors.SeasonNotActive.Code, "errorCode"),
                    (CropSeasonErrors.InvalidAdjustmentStatusTransition.Code, "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },
    };
}
