using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareSchedule.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;

internal sealed class GetCareScheduleQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    ICropSeasonRepository cropSeasonRepository,
    ICareScheduleQueries careScheduleQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetCareScheduleQuery, Result<CareScheduleResponseDto>>
{
    public async Task<Result<CareScheduleResponseDto>> Handle(
        GetCareScheduleQuery request,
        CancellationToken cancellationToken)
    {
        Guid resolvedOrchardId;

        if (request.OrchardId.HasValue)
        {
            resolvedOrchardId = request.OrchardId.Value;
            var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(resolvedOrchardId, cancellationToken);
            if (orchard is null || orchard.OwnerId != currentUser.Id)
            {
                return Result.Failure<CareScheduleResponseDto>(MemberOrchardErrors.NotFound(resolvedOrchardId));
            }

            if (request.CropSeasonId.HasValue)
            {
                var season = await cropSeasonRepository.GetWithZoneByIdAsNoTrackingAsync(request.CropSeasonId.Value, cancellationToken);
                if (season is null || season.Zone is null || season.Zone.MemberOrchardId != resolvedOrchardId)
                {
                    return Result.Failure<CareScheduleResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId.Value));
                }
            }
        }
        else if (request.CropSeasonId.HasValue)
        {
            var season = await cropSeasonRepository.GetWithZoneByIdAsNoTrackingAsync(request.CropSeasonId.Value, cancellationToken);
            if (season is null || season.Zone is null)
            {
                return Result.Failure<CareScheduleResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId.Value));
            }

            resolvedOrchardId = season.Zone.MemberOrchardId;
            var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(resolvedOrchardId, cancellationToken);
            if (orchard is null || orchard.OwnerId != currentUser.Id)
            {
                return Result.Failure<CareScheduleResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId.Value));
            }
        }
        else
        {
            return Result.Failure<CareScheduleResponseDto>(MemberOrchardErrors.NotFound(Guid.Empty));
        }

        var asOfDate = timeProvider.GetVietnamToday();

        try
        {
            var response = await careScheduleQueries.GetScheduleTimelineAsync(
                resolvedOrchardId,
                currentUser.Id,
                request.CropSeasonId,
                request.ZoneId,
                request.StageId,
                request.FromDate,
                request.ToDate,
                request.CareType,
                request.Status,
                request.OperationalState,
                request.PageNumber,
                request.PageSize,
                asOfDate,
                cancellationToken);

            if (response is null)
            {
                return request.OrchardId.HasValue && !request.CropSeasonId.HasValue
                    ? Result.Failure<CareScheduleResponseDto>(MemberOrchardErrors.NotFound(resolvedOrchardId))
                    : request.CropSeasonId.HasValue
                        ? Result.Failure<CareScheduleResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId.Value))
                        : Result.Failure<CareScheduleResponseDto>(MemberOrchardErrors.NotFound(resolvedOrchardId));
            }

            return Result.Success(response);
        }
        catch (SnapshotIsolationUnavailableException)
        {
            return Result.Failure<CareScheduleResponseDto>(CareScheduleErrors.ConsistentReadUnavailable);
        }
    }
}
