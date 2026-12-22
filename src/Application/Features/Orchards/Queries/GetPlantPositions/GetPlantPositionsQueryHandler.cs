using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;

internal sealed class GetPlantPositionsQueryHandler(
    IPlantPositionQueries plantPositionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPlantPositionsQuery, Result<PlantPositionListResponse>>
{
    private const int MaxPositionsBudget = 2000;

    public async Task<Result<PlantPositionListResponse>> Handle(
        GetPlantPositionsQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var result = await plantPositionQueries.GetPositionsListAsync(
            request.OrchardId,
            request.ZoneId,
            request.RowId,
            currentUser.Id,
            ct);

        if (result.IsFailure)
        {
            return Result.Failure<PlantPositionListResponse>(result.Error);
        }

        if (result.Value.RowCount > MaxPositionsBudget)
        {
            return Result.Failure<PlantPositionListResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        return result;
    }
}
