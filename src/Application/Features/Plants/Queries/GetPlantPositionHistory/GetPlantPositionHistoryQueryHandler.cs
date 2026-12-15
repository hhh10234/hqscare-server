using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;

internal sealed class GetPlantPositionHistoryQueryHandler(
    IPlantQueries plantQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPlantPositionHistoryQuery, Result<PlantPositionHistoryResponse>>
{
    public async Task<Result<PlantPositionHistoryResponse>> Handle(
        GetPlantPositionHistoryQuery request,
        CancellationToken cancellationToken)
    {
        var history = await plantQueries.GetPositionHistoryAsync(currentUser.Id, request.PositionId, cancellationToken);

        // A position of another owner's orchard and a missing position both return 404, so ids of other orchards reveal nothing.
        return history is null
            ? Result.Failure<PlantPositionHistoryResponse>(PlantPositionErrors.NotFound(request.PositionId))
            : Result.Success(history);
    }
}
