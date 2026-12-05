using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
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

        if (request.HasObsoleteFruitTypeQuery)
        {
            return Result.Failure<OrchardSpatialSummaryDto>(ValidationError.FromItems(
                [new ValidationErrorItem("fruitType", CommonValidationCodes.FruitTypeUnsupported,
                    "The fruit type code filter is no longer supported. Use fruitTypeId instead.")]));
        }

        return await orchardQueries.GetSpatialSummaryAsync(
            request.OrchardId,
            currentUser.Id,
            request.ZoneId,
            request.VarietyId,
            request.IncludeRowBreakdown,
            request.FruitTypeId,
            cancellationToken);
    }
}
