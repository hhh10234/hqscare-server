using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.SetExpectedYield;

internal sealed class SetExpectedYieldCommandHandler(ICropSeasonRepository seasons, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock) : IRequestHandler<SetExpectedYieldCommand, Result>
{
    public async Task<Result> Handle(SetExpectedYieldCommand command, CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(actor))
        {
            return Result.Failure(SeasonAuthority.Forbidden);
        }

        var season = await seasons.GetForRenameAsync(command.Id, ct);
        if (season is null || season.Zone?.MemberOrchard?.OwnerId is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(command.Id));
        }
        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !season.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        var before = Snapshot(season);
        var set = season.SetExpectedYield(command.ExpectedYieldKg, command.HarvestFrom, command.HarvestTo);
        if (set.IsFailure || Snapshot(season) == before)
        {
            return set;
        }
        await histories.AddAsync(ChangeHistory.Create("CropSeason", season.Id, "Update", "ExpectedYieldKg,ExpectedHarvestFrom,ExpectedHarvestTo",
            before, Snapshot(season), null, actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success();
    }

    private static string Snapshot(CropSeason season) =>
        JsonSerializer.Serialize(new { season.ExpectedYieldKg, season.ExpectedHarvestFrom, season.ExpectedHarvestTo });
}
