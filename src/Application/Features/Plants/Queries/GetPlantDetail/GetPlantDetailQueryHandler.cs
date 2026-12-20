using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Plants.Queries.GetPlantDetail;

internal sealed class GetPlantDetailQueryHandler(
    IPlantQueries plantQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPlantDetailQuery, Result<PlantDetailResponse>>
{
    public async Task<Result<PlantDetailResponse>> Handle(GetPlantDetailQuery request, CancellationToken cancellationToken)
    {
        var detail = await plantQueries.GetDetailAsync(currentUser.Id, request.Id, cancellationToken);

        // A plant of another owner's orchard and a missing plant both return 404, so ids of other orchards reveal nothing.
        return detail is null
            ? Result.Failure<PlantDetailResponse>(PlantErrors.NotFound(request.Id))
            : Result.Success(detail);
    }
}
