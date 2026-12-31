using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

internal sealed class GetCropSeasonsPagedQueryHandler(
    ICropSeasonQueries queries,
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetCropSeasonsPagedQuery, Result<PaginatedList<CropSeasonSummaryResponse>>>
{
    public async Task<Result<PaginatedList<CropSeasonSummaryResponse>>> Handle(
        GetCropSeasonsPagedQuery request,
        CancellationToken cancellationToken)
    {
        if (!SeasonAuthority.CanManage(currentUser) && request.MemberOrchardId is null)
        {
            return Result.Failure<PaginatedList<CropSeasonSummaryResponse>>(SeasonAuthority.Forbidden);
        }
        if (!SeasonAuthority.CanManage(currentUser) && !await orchardQueries.OrchardBelongsToOwnerAsync(request.MemberOrchardId!.Value, currentUser.Id, cancellationToken))
        {
            return Result.Failure<PaginatedList<CropSeasonSummaryResponse>>(MemberOrchardErrors.NotFound(request.MemberOrchardId!.Value));
        }

        var result = await queries.GetPagedAsync(request, currentUser.Id, cancellationToken);
        return Result.Success(result);
    }
}
