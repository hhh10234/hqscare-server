using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.UpdateCropSeason;

internal sealed class UpdateCropSeasonCommandHandler(
    ICropSeasonRepository seasons,
    ICropSeasonCloseRepository closeLookup,
    ICropSeasonQueries queries,
    IZoneRepository zones,
    IVarietyLifecycleRepository lifecycles,
    IProtocolAdoptionRepository adoptions,
    IChangeHistoryRepository history,
    IStageLockTransactionManager locks,
    IPublicationTransactionManager publicationLocks,
    ICurrentUser user,
    IClientIpProvider ip,
    TimeProvider clock) : IRequestHandler<UpdateCropSeasonCommand, Result>
{
    public async Task<Result> Handle(UpdateCropSeasonCommand command, CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(user))
        {
            return Result.Failure(SeasonAuthority.Forbidden);
        }

        var input = command.Request;
        if (await closeLookup.GetClosePrecheckAsync(command.Id, user.Id, ct) is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(command.Id));
        }

        var transaction = await locks.BeginSeasonLockAsync(command.Id, ct);
        var season = await seasons.GetForRenameAsync(command.Id, ct);
        var result = await ApplyAsync(season, command.Id, input, ct);
        if (result.IsFailure)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
        }

        return result;
    }

    private async Task<Result> ApplyAsync(CropSeason? season, Guid id, UpdateCropSeasonRequest input, CancellationToken ct)
    {
        if (season is null || season.Zone?.MemberOrchard?.OwnerId is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(id));
        }

        if (!RowVersionHelper.TryParse(input.RowVersion, out var version) || !season.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        var previous = Snapshot(season);
        var changesSetup = input.ZoneId != season.ZoneId || input.VarietyId != season.VarietyId
            || input.CurrentLifecycleStageId != season.CurrentLifecycleStageId
            || input.BaselineLifecycleId != season.BaselineLifecycleId
            || input.InitialSeasonalStageId != season.InitialSeasonalStageId
            || input.StartDate != season.StartDate || input.EndDate != season.EndDate;
        var result = changesSetup
            ? await ChangeSetupAsync(season, input, ct)
            : season.Rename(input.SeasonName);
        if (result.IsFailure)
        {
            return result;
        }

        var updated = Snapshot(season);
        if (previous != updated)
        {
            await history.AddAsync(ChangeHistory.Create(
                "CropSeason", id, "Update", changesSetup ? "Setup" : "SeasonName", previous, updated,
                reason: null, changedBy: user.Id, actorType: ActorType.User,
                changedAt: clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        }

        return Result.Success();
    }

    private async Task<Result> ChangeSetupAsync(CropSeason season, UpdateCropSeasonRequest input, CancellationToken ct)
    {
        if (!await seasons.CanChangeSetupAsync(season.Id, ct))
        {
            return Result.Failure(CropSeasonErrors.EditFieldsLocked);
        }

        var orchardId = season.Zone!.MemberOrchardId;
        var zone = await zones.GetByIdAsync(input.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchardId)
        {
            return Result.Failure(ZoneErrors.NotFound(input.ZoneId));
        }

        await publicationLocks.LockProtocolVarietyAsync(input.VarietyId, null, ct);
        if (!await lifecycles.IsVisibleToOrchardAsync(input.BaselineLifecycleId, orchardId, ct))
        {
            return Result.Failure(VarietyLifecycleErrors.NotFound(input.BaselineLifecycleId));
        }

        var lifecycle = await lifecycles.GetWithStagesByIdAsync(input.BaselineLifecycleId, ct);
        if (lifecycle is null)
        {
            return Result.Failure(VarietyLifecycleErrors.NotFound(input.BaselineLifecycleId));
        }

        var today = clock.GetVietnamToday();
        var eligibility = ProtocolEligibility.CheckEffectiveDate(lifecycle, today);
        if (eligibility.IsFailure)
        {
            return eligibility;
        }

        var adoption = await adoptions.GetByLifecycleAndOrchardAsync(lifecycle.Id, orchardId, ct);
        if (season.Zone.MemberOrchard!.Status != OrchardStatus.Active || !ProtocolEligibility.HasAssignment(lifecycle, adoption, orchardId))
        {
            return Result.Failure(CropSeasonErrors.ProtocolScopeExcluded);
        }

        var current = await lifecycles.CheckCurrentForOrchardAsync(lifecycle, orchardId, today, ct);
        if (current.IsFailure)
        {
            return current;
        }

        // Existing pins may change only through the reviewed transition workflow.
        if (input.BaselineLifecycleId != season.BaselineLifecycleId)
        {
            return Result.Failure(CropSeasonErrors.EditFieldsLocked);
        }

        if ((season.ZoneId != input.ZoneId || season.VarietyId != input.VarietyId)
            && await seasons.HasActiveSeasonAsync(input.ZoneId, input.VarietyId, ct))
        {
            return Result.Failure(CropSeasonErrors.ActiveSeasonAlreadyExists);
        }

        if (!await queries.HasActivePlantsInZoneAsync(input.ZoneId, input.VarietyId, ct))
        {
            return Result.Failure(CropSeasonErrors.NoActivePlantsInZone);
        }

        var proposed = CropSeason.Create(input.ZoneId, input.VarietyId, input.CurrentLifecycleStageId,
            input.BaselineLifecycleId, input.InitialSeasonalStageId, input.SeasonName, input.StartDate,
            input.EndDate, lifecycle, zone);
        return proposed.IsSuccess ? season.ReplaceSetup(proposed.Value) : Result.Failure(proposed.Error);
    }

    private static string Snapshot(CropSeason season) => JsonSerializer.Serialize(new
    {
        season.ZoneId, season.VarietyId, season.CurrentLifecycleStageId, season.BaselineLifecycleId,
        season.InitialSeasonalStageId, season.SeasonName, season.StartDate, season.EndDate
    });
}
