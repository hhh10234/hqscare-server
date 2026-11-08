using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

internal sealed class GetCropSeasonsPagedQueryHandler(
    ICropSeasonQueries queries,
    IMemberOrchardRepository memberOrchardRepository,
    ICurrentUser currentUser)
    : IRequestHandler<GetCropSeasonsPagedQuery, Result<PaginatedList<CropSeasonSummaryDto>>>
{
    public async Task<Result<PaginatedList<CropSeasonSummaryDto>>> Handle(
        GetCropSeasonsPagedQuery request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.MemberOrchardId!.Value, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<CropSeasonSummaryDto>>(MemberOrchardErrors.NotFound(request.MemberOrchardId.Value));
        }

        var result = await queries.GetPagedAsync(request, currentUser.Id, cancellationToken);
        return Result.Success(result);
    }
}
