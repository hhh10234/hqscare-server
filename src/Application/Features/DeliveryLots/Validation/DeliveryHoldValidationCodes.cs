using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Validation;

public static class DeliveryHoldValidationCodes
{
    [ValidationCodeMetadata(Description = "A safety hold identifier is required.",
        Conditions = "The season or request identifier is empty.", Distinctions = "The request identifier is stable across retries.",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FieldRequired = "DeliveryHold.Field.Required";

    [ValidationCodeMetadata(Description = "A decision must place or release one hold.",
        Conditions = "An assignment, reason or evidence reference is missing, too long or inconsistent.",
        Distinctions = "Placement requires a reason and assigned verifier. Release requires only a reference.",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DecisionInvalid = "DeliveryHold.Decision.Invalid";
}
