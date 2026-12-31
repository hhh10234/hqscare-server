using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.RenameCropSeason;

internal sealed class RenameCropSeasonCommandHandler(
    ICropSeasonRepository seasons,
    IChangeHistoryRepository history,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider timeProvider) : IRequestHandler<RenameCropSeasonCommand, Result>
{
    public async Task<Result> Handle(RenameCropSeasonCommand request, CancellationToken cancellationToken)
    {
        if (!SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure(SeasonAuthority.Forbidden);
        }

        var season = await seasons.GetForRenameAsync(request.Id, cancellationToken);
        if (season is null || season.Zone?.MemberOrchard?.OwnerId is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(request.Id));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalVersion)
            || !season.RowVersion.AsSpan().SequenceEqual(originalVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var previousName = season.SeasonName;
        var result = season.Rename(request.SeasonName);
        if (result.IsFailure || season.SeasonName == previousName)
        {
            return result;
        }

        var entry = ChangeHistory.Create(
            entityType: "CropSeason",
            entityId: season.Id,
            action: "Update",
            changedFields: "SeasonName",
            oldValues: JsonSerializer.Serialize(new { seasonName = previousName }),
            newValues: JsonSerializer.Serialize(new { seasonName = season.SeasonName }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);
        await history.AddAsync(entry, cancellationToken);
        return Result.Success();
    }
}
