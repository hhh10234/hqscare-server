using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.CancelCropSeason;

internal sealed class CancelCropSeasonCommandHandler(
    ICropSeasonRepository seasons,
    ICropSeasonCloseRepository closeLookup,
    IChangeHistoryRepository history,
    ICurrentUser user,
    IClientIpProvider ip,
    IStageLockTransactionManager locks,
    TimeProvider clock) : IRequestHandler<CancelCropSeasonCommand, Result>
{
    public async Task<Result> Handle(CancelCropSeasonCommand command, CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(user))
        {
            return Result.Failure(SeasonAuthority.Forbidden);
        }

        if (await closeLookup.GetClosePrecheckAsync(command.Id, user.Id, ct) is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(command.Id));
        }

        var transaction = await locks.BeginSeasonLockAsync(command.Id, ct);
        var season = await seasons.GetForRenameAsync(command.Id, ct);
        var result = await CancelAsync(season, command, ct);
        if (result.IsFailure)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
        }

        return result;
    }

    private async Task<Result> CancelAsync(CropSeason? season, CancelCropSeasonCommand command, CancellationToken ct)
    {
        if (season is null || season.Zone?.MemberOrchard?.OwnerId is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(command.Id));
        }

        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !season.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        if (!await seasons.CanChangeSetupAsync(season.Id, ct))
        {
            return Result.Failure(CropSeasonErrors.CancelDependenciesExist);
        }

        var result = season.Cancel();
        if (result.IsFailure)
        {
            return result;
        }

        await history.AddAsync(ChangeHistory.Create("CropSeason", season.Id, "Update", "Status",
            JsonSerializer.Serialize(new { Status = nameof(CropSeasonStatus.Active) }),
            JsonSerializer.Serialize(new { Status = nameof(CropSeasonStatus.Cancelled) }),
            reason: command.Reason.Trim(), changedBy: user.Id, actorType: ActorType.User,
            changedAt: clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success();
    }
}
