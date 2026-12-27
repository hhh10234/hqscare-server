using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class DeliveryHoldErrors
{
    [ErrorMetadata(Description = "An active safety hold prevents delivery.",
        Conditions = "A safety hold still applies to the source season.",
        Distinctions = "Independent of PHI and of other release decisions.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Active = Error.Conflict("DeliveryHold.Active", "An active safety hold prevents delivery.");

    [ErrorMetadata(Description = "The safety hold decision conflicts with the current record.",
        Conditions = "A duplicate identifier, changed evidence or invalid assignment prevents the decision.",
        Distinctions = "Repeating the same decision with identical evidence is safe.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Conflict = Error.Conflict("DeliveryHold.Conflict", "The safety hold decision conflicts with the current record.");

    [ErrorMetadata(Description = "The safety hold is not available.",
        Conditions = "The season or hold is missing or the reviewer is not assigned.",
        Distinctions = "No other season or assignment is disclosed.",
        DefaultHttpStatus = 404, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotFound = Error.NotFound("DeliveryHold.NotFound", "The safety hold is not available.");
}
