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

internal sealed class SetExpectedYieldCommandHandler(ICropSeasonRepository seasons, IYieldHistoryQueries yields, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock) : IRequestHandler<SetExpectedYieldCommand, Result>
{
    public async Task<Result> Handle(SetExpectedYieldCommand command, CancellationToken ct)
    {
        var season = await seasons.GetForRenameAsync(command.Id, ct);
        if (season is null || season.Zone?.MemberOrchard?.OwnerId != actor.Id)
        {
            return Result.Failure(CropSeasonErrors.NotFound(command.Id));
        }
        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !season.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        var before = Snapshot(season);
        // GBR-153: what the system recorded in earlier seasons wins over the figure the owner remembers.
        var previous = command.Outlook is null ? command.PreviousYieldKg : (await yields.GetAsync(season.Id, actor.Id, ct))?.AverageKg ?? command.PreviousYieldKg;
        var set = season.SetExpectedYield(command.Outlook, previous, command.HarvestFrom, command.HarvestTo);
        if (set.IsFailure || Snapshot(season) == before)
        {
            return set;
        }
        await histories.AddAsync(ChangeHistory.Create("CropSeason", season.Id, "Update", "YieldOutlook,PreviousYieldKg,ExpectedYieldKg,ExpectedHarvestFrom,ExpectedHarvestTo",
            before, Snapshot(season), null, actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success();
    }

    private static string Snapshot(CropSeason season) =>
        JsonSerializer.Serialize(new { YieldOutlook = season.YieldOutlook?.ToString(), season.PreviousYieldKg, season.ExpectedYieldKg, season.ExpectedHarvestFrom,
            season.ExpectedHarvestTo });
}
