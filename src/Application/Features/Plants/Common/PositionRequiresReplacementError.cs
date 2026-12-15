using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants.Common;

public sealed record PositionRequiresReplacementError : Error
{
    public PositionRequiresReplacementError(IReadOnlyList<Guid> requiresReplacementPositionIds)
        : base(PlantErrors.PositionRequiresReplacement.Code,
               PlantErrors.PositionRequiresReplacement.Description,
               ErrorType.Conflict)
    {
        RequiresReplacementPositionIds = requiresReplacementPositionIds;
    }

    public IReadOnlyList<Guid> RequiresReplacementPositionIds { get; init; }
}
