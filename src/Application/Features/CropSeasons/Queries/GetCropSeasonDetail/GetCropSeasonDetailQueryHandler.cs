using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonDetail;

internal sealed class GetCropSeasonDetailQueryHandler(
    ICropSeasonQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetCropSeasonDetailQuery, Result<CropSeasonDetailDto>>
{
    public async Task<Result<CropSeasonDetailDto>> Handle(
        GetCropSeasonDetailQuery request,
        CancellationToken cancellationToken)
    {
        var season = await queries.GetByIdAsync(request.Id, currentUser.Id, cancellationToken);
        if (season is null)
        {
            return Result.Failure<CropSeasonDetailDto>(CropSeasonErrors.NotFound(request.Id));
        }

        return Result.Success(season);
    }
}
