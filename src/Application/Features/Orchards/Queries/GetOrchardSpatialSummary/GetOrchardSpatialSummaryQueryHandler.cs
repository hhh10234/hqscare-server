using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;

internal sealed class GetOrchardSpatialSummaryQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardSpatialSummaryQuery, Result<OrchardSpatialSummaryDto>>
{
    public async Task<Result<OrchardSpatialSummaryDto>> Handle(
        GetOrchardSpatialSummaryQuery request,
        CancellationToken cancellationToken)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(
            request.OrchardId,
            currentUser.Id,
            cancellationToken);

        if (!belongsToOwner)
        {
            return Result.Failure<OrchardSpatialSummaryDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var fruitType = OrchardSpatialSummaryCalculator.NormalizeFruitType(request.FruitType);

        return await orchardQueries.GetSpatialSummaryAsync(
            request.OrchardId,
            currentUser.Id,
            request.ZoneId,
            request.VarietyId,
            fruitType,
            request.IncludeRowBreakdown,
            request.FruitTypeId,
            cancellationToken);
    }
}
