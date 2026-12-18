using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetAllZones;

internal sealed class GetAllZonesQueryHandler(
    IOrchardQueries orchardQueries,
    IZoneMapPayloadBudgetGuard payloadBudgetGuard,
    ICurrentUser currentUser)
    : IRequestHandler<GetAllZonesQuery, Result<ZoneMapListResponse>>
{
    public async Task<Result<ZoneMapListResponse>> Handle(
        GetAllZonesQuery request,
        CancellationToken ct)
    {
        var queryResult = await orchardQueries.GetAllZonesAsync(request.OrchardId, currentUser.Id, ct);
        if (queryResult.IsFailure)
        {
            return queryResult;
        }

        var budgetResult = payloadBudgetGuard.EnsureWithinBudget(queryResult.Value, ct);
        if (budgetResult.IsFailure)
        {
            return Result.Failure<ZoneMapListResponse>(budgetResult.Error);
        }

        return queryResult;
    }
}
