using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class HarvestGradeErrors
{
    public const string NotFoundCode = "HarvestGrade.NotFound";
    public const string DuplicateNameCode = "HarvestGrade.DuplicateName";
    public const string InvalidStatusTransitionCode = "HarvestGrade.InvalidStatusTransition";
    public const string CannotDeleteReferencedCode = "HarvestGrade.CannotDeleteReferenced";
    public const string InvalidOrderCode = "HarvestGrade.InvalidOrder";
    public const string OrchardOwnershipMismatchCode = "HarvestGrade.OrchardOwnershipMismatch";
    public const string MemberOrchardIdRequiredCode = "HarvestGrade.MemberOrchardIdRequired";
    public const string VarietyIdRequiredCode = "HarvestGrade.VarietyIdRequired";
    public const string GradeNameRequiredCode = "HarvestGrade.GradeNameRequired";
    public const string GradeNameExceedsLengthCode = "HarvestGrade.GradeNameExceedsLength";
    public const string DescriptionExceedsLengthCode = "HarvestGrade.DescriptionExceedsLength";
    public const string AlreadyRetiredCode = "HarvestGrade.AlreadyRetired";
    public const string LimitExceededCode = "HarvestGrade.LimitExceeded";

    [ErrorMetadata(NotFoundCode,
        Description = "The harvest grade was not found.",
        Conditions = "The specified harvest grade ID does not exist.",
        Distinctions = "Distinct from authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Harvest grade with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Duplicate harvest grade name in orchard and variety.",
        Conditions = "Attempting to create or update a harvest grade with a name already existing for the same orchard and variety.",
        Distinctions = "Enforces unique grade name per orchard and variety.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DuplicateName =
        Error.Conflict(DuplicateNameCode, "A harvest grade with the specified name already exists for this orchard and variety.");

    [ErrorMetadata(
        Description = "Invalid harvest grade lifecycle status transition.",
        Conditions = "Attempting to transition from Retired back to Active.",
        Distinctions = "Enforces unidirectional Active -> Retired status transition.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStatusTransition =
        Error.Conflict(InvalidStatusTransitionCode, "Transitioning a retired harvest grade back to active is not permitted.");

    [ErrorMetadata(
        Description = "Cannot delete or alter referenced harvest grade.",
        Conditions = "Attempting to delete or alter a harvest grade that is referenced by harvest records or summary reports.",
        Distinctions = "Enforces referential integrity on harvest grades.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotDeleteReferenced =
        Error.Conflict(CannotDeleteReferencedCode, "The harvest grade cannot be deleted because it is referenced by existing harvest records.");

    [ErrorMetadata(
        Description = "Invalid harvest grade display order.",
        Conditions = "The specified grade order is less than or equal to zero.",
        Distinctions = "Enforces positive display order for grading hierarchy.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidOrder =
        Error.Validation(InvalidOrderCode, "Grade order must be a positive integer greater than zero.");

    [ErrorMetadata(
        Description = "Orchard ownership mismatch for harvest grade.",
        Conditions = "The harvest grade does not belong to the orchard owned by the current user.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404 Not Found.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardOwnershipMismatch =
        Error.NotFound(OrchardOwnershipMismatchCode, "The requested orchard resource was not found.");

    [ErrorMetadata(
        Description = "Member orchard identifier is required for harvest grade.",
        Conditions = "Member orchard identifier is Guid.Empty.",
        Distinctions = "Enforces non-empty orchard ownership for harvest grade.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MemberOrchardIdRequired =
        Error.Validation(MemberOrchardIdRequiredCode, "Member orchard identifier is required.");

    [ErrorMetadata(
        Description = "Variety identifier is required for harvest grade.",
        Conditions = "Variety identifier is Guid.Empty.",
        Distinctions = "Enforces non-empty crop variety reference for harvest grade.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error VarietyIdRequired =
        Error.Validation(VarietyIdRequiredCode, "Variety identifier is required.");

    [ErrorMetadata(
        Description = "Grade name is required.",
        Conditions = "Grade name is null, empty, or whitespace.",
        Distinctions = "Enforces mandatory grade name for classification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeNameRequired =
        Error.Validation(GradeNameRequiredCode, "Grade name cannot be empty.");

    [ErrorMetadata(
        Description = "Grade name exceeds maximum allowed length.",
        Conditions = "Grade name exceeds 50 characters.",
        Distinctions = "Enforces string column length limit on harvest grades.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error GradeNameExceedsLength =
        Error.Validation(GradeNameExceedsLengthCode, "Grade name cannot exceed 50 characters.");

    [ErrorMetadata(
        Description = "Description exceeds maximum allowed length.",
        Conditions = "Description exceeds 500 characters.",
        Distinctions = "Enforces string column length limit on harvest grade description.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DescriptionExceedsLength =
        Error.Validation(DescriptionExceedsLengthCode, "Description cannot exceed 500 characters.");

    [ErrorMetadata(
        Description = "The harvest grade is already retired.",
        Conditions = "Attempting to retire a harvest grade whose Status is already Retired.",
        Distinctions = "Distinct from HarvestGrade.InvalidStatusTransition (reactivating a retired grade).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyRetired =
        Error.Conflict(AlreadyRetiredCode, "The harvest grade is already retired.");

    [ErrorMetadata(
        Description = "Harvest grade limit reached for the orchard and variety.",
        Conditions = "Attempting to create a harvest grade when the orchard already has 50 grades (active or retired) for the variety.",
        Distinctions = "Bounds the unpaged grade list of one orchard and variety; distinct from HarvestGrade.DuplicateName.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LimitExceeded =
        Error.Conflict(LimitExceededCode, "The orchard already has the maximum number of harvest grades for this variety.");
}
