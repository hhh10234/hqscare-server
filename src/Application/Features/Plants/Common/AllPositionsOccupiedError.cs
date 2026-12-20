using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants.Common;

public sealed record AllPositionsOccupiedError : Error
{
    public static AllPositionsOccupiedError ForSelected(IReadOnlyList<Guid> occupiedPositionIds) =>
        new(occupiedPositionIds, null, occupiedPositionIds.Count);

    public static AllPositionsOccupiedError ForAllEmpty(Guid rowId, long occupiedCount) =>
        new(null, rowId, occupiedCount);

    private AllPositionsOccupiedError(IReadOnlyList<Guid>? occupiedPositionIds, Guid? rowId, long occupiedCount)
        : base(PlantErrors.AllPositionsOccupied.Code,
               PlantErrors.AllPositionsOccupied.Description,
               ErrorType.Conflict)
    {
        OccupiedPositionIds = occupiedPositionIds;
        RowId = rowId;
        OccupiedCount = occupiedCount;
    }

    public IReadOnlyList<Guid>? OccupiedPositionIds { get; init; }
    public Guid? RowId { get; init; }
    public long OccupiedCount { get; init; }
}
