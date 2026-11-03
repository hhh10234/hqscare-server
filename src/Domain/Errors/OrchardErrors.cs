using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OrchardErrors
{
    [ErrorMetadata(
        Description = "Boundary changes are forbidden when updating administrative orchard information.",
        Conditions = "An administrative orchard update includes the boundaryPolygon property, including an explicit null value.",
        Distinctions = "Distinct from role-based authorization; boundary changes must use the dedicated spatial workflow.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BoundaryModificationForbidden =
        Error.Forbidden("Orchard.BoundaryModificationForbidden",
            "Boundary changes are not allowed when updating administrative orchard information.");
}
