using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants.Common;

public sealed record StaleConfirmationSnapshotError : Error
{
    public const string DefaultReason = "SnapshotMismatch";

    public StaleConfirmationSnapshotError(string reason = DefaultReason)
        : base(PlantErrors.StaleConfirmationSnapshot.Code,
               PlantErrors.StaleConfirmationSnapshot.Description,
               ErrorType.Conflict)
    {
        StaleSnapshotReason = reason;
    }

    public string StaleSnapshotReason { get; init; }
}
