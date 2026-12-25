using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Dashboards.Validation;
using HQSCare.Application.Features.ProtocolCompliance.Validation;
using HQSCare.Domain.Errors;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateHarvestAndReportingOracle() => new()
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
}
