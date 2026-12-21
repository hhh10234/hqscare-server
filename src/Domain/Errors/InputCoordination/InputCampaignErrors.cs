using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputCampaignErrors
{
    [ErrorMetadata(
        Description = "The input campaign cannot be cancelled.",
        Conditions = "The campaign is outside registration or purchase activity already exists.",
        Distinctions = "Draft campaigns use the draft deletion operation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CancellationNotAllowed =
        Error.Conflict("InputCampaign.CancellationNotAllowed", "Only open or registration-closed campaigns without purchase activity can be cancelled.");

    public const string RegistrationNotStartedCode = "InputCampaign.RegistrationNotStarted";
    public const string InvalidRegistrationPeriodCode = "InputCampaign.InvalidRegistrationPeriod";

    [ErrorMetadata(Description = "Campaign registration has not started.", Conditions = "Demand is created, restored, revised or withdrawn before RegistrationStartDate.", Distinctions = "The campaign may be published while its registration window is still in the future.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RegistrationNotStarted = Error.Validation(RegistrationNotStartedCode, "Registration for this campaign has not started.");

    [ErrorMetadata(Description = "The registration period is invalid.", Conditions = "RegistrationStartDate is after RegistrationDeadline.", Distinctions = "Legacy campaigns with an unknown start date remain supported.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidRegistrationPeriod = Error.Validation(InvalidRegistrationPeriodCode, "Registration start date must not be after the registration deadline.");
    public const string NotFoundCode = "InputCampaign.NotFound";
    public const string InvalidOfferedQuantityCode = "InputCampaign.InvalidOfferedQuantity";
    public const string CannotPublishWithoutItemsOrValidDeadlineCode = "InputCampaign.CannotPublishWithoutItemsOrValidDeadline";
    public const string CampaignNotOpenCode = "InputCampaign.CampaignNotOpen";
    public const string RegistrationDeadlineExpiredCode = "InputCampaign.RegistrationDeadlineExpired";
    public const string CampaignNotReadyForPurchaseCode = "InputCampaign.CampaignNotReadyForPurchase";
    public const string CampaignAlreadyClosedCode = "InputCampaign.CampaignAlreadyClosed";
    public const string ContextResolutionFailedCode = "InputCampaign.ContextResolutionFailed";

    [ErrorMetadata(NotFoundCode,
        Description = "The input campaign was not found.",
        Conditions = "The specified input campaign identifier does not exist.",
        Distinctions = "Distinct from authorization or demand errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Input campaign with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Offered quantity must be positive for limited offer campaigns.",
        Conditions = "Campaign mode is QuantityLimitedOffer and offered quantity is less than or equal to zero.",
        Distinctions = "Enforces positive offered quantity invariant on limited offer campaigns.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidOfferedQuantity =
        Error.Validation(InvalidOfferedQuantityCode, "Offered quantity must be greater than zero for quantity limited offer campaigns.");

    [ErrorMetadata(
        Description = "Cannot publish campaign without items or valid registration deadline.",
        Conditions = "Attempting to publish an input campaign that has no items or whose registration deadline has already passed.",
        Distinctions = "Enforces campaign publication preconditions.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotPublishWithoutItemsOrValidDeadline =
        Error.Validation(CannotPublishWithoutItemsOrValidDeadlineCode, "Cannot publish campaign without items or with an expired registration deadline.");

    [ErrorMetadata(
        Description = "The input campaign is not open for registration.",
        Conditions = "Attempting to register, modify, or withdraw demand when the campaign status is not Open.",
        Distinctions = "Enforces campaign lifecycle registration window.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CampaignNotOpen =
        Error.Validation(CampaignNotOpenCode, "Input campaign is not open for demand registration.");

    [ErrorMetadata(
        Description = "Registration deadline has expired.",
        Conditions = "Attempting to register, modify, or withdraw demand after the campaign registration deadline has passed.",
        Distinctions = "Enforces deadline expiration guard on member demands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RegistrationDeadlineExpired =
        Error.Validation(RegistrationDeadlineExpiredCode, "The registration deadline for this campaign has expired.");

    [ErrorMetadata(
        Description = "Campaign is not ready for purchase confirmation.",
        Conditions = "Attempting to confirm purchase when campaign is not in RegistrationClosed status.",
        Distinctions = "Enforces purchase lifecycle state prerequisite.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CampaignNotReadyForPurchase =
        Error.Validation(CampaignNotReadyForPurchaseCode, "Campaign must be in RegistrationClosed status to confirm purchase.");

    [ErrorMetadata(
        Description = "Campaign is already closed or purchased.",
        Conditions = "Attempting an operation restricted to earlier lifecycle stages on a purchased or closed campaign.",
        Distinctions = "Enforces terminal lifecycle state invariability.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CampaignAlreadyClosed =
        Error.Validation(CampaignAlreadyClosedCode, "The campaign has already completed purchase or closed.");

    [ErrorMetadata(
        Description = "Required campaign demands could not be resolved or contain demands belonging to a different campaign.",
        Conditions = "Confirming purchase when campaign demands are unresolved or belong to another campaign.",
        Distinctions = "Enforces fail-closed context resolution guard on purchase confirmation per SPEC FE-01:143.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContextResolutionFailed =
        Error.Validation(ContextResolutionFailedCode, "Required campaign demands could not be resolved or contain demands belonging to a different campaign.");
}
