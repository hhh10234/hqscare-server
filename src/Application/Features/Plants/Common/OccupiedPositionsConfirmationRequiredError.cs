using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants.Common;

public sealed record OccupiedPositionsConfirmationRequiredError : Error
{
    public OccupiedPositionsConfirmationRequiredError(
        IReadOnlyList<Guid> occupiedPositionIds,
        int remainingEmptyCount,
        string confirmationSnapshotToken)
        : base(PlantErrors.OccupiedPositionsConfirmationRequired.Code,
               PlantErrors.OccupiedPositionsConfirmationRequired.Description,
               ErrorType.Conflict)
    {
        OccupiedPositionIds = occupiedPositionIds;
        OccupiedCount = occupiedPositionIds.Count;
        RemainingEmptyCount = remainingEmptyCount;
        ConfirmationSnapshotToken = confirmationSnapshotToken;
    }

    public IReadOnlyList<Guid> OccupiedPositionIds { get; init; }
    public int OccupiedCount { get; init; }
    public int RemainingEmptyCount { get; init; }
    public string ConfirmationSnapshotToken { get; init; }
}
