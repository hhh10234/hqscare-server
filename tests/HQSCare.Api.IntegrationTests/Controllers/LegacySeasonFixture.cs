using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Api.IntegrationTests.Controllers;

// Persist the original setup-only state for compatibility and transaction tests.
// New HTTP openings always include a plan and cannot produce this state.
internal static class LegacySeasonFixture
{
    internal static async Task<CreateCropSeasonResponse> SeedLegacySetupAsync(
        CustomWebApplicationFactory factory, CreateCropSeasonCommand command, Guid? originalActor = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zone = await db.Zones.SingleAsync(z => z.Id == command.ZoneId);
        var baseline = await db.VarietyLifecycles.Include(l => l.Stages).ThenInclude(l => l.SeasonalStages)
            .SingleAsync(l => l.Id == command.BaselineLifecycleId);
        var season = CropSeason.Create(zone.Id, command.VarietyId!.Value, command.CurrentLifecycleStageId!.Value,
            baseline.Id, command.InitialSeasonalStageId!.Value, command.SeasonName!, command.StartDate!.Value,
            command.EndDate, baseline, zone).Value;
        db.CropSeasons.Add(season);
        if (originalActor.HasValue)
        {
            db.ChangeHistories.Add(ChangeHistory.Create(nameof(CropSeason), season.Id, "Create", null, null,
                System.Text.Json.JsonSerializer.Serialize(command), null, originalActor, ActorType.User, TimeProvider.System.GetUtcNow(), null));
        }
        await db.SaveChangesAsync();
        return new CreateCropSeasonResponse { Id = season.Id, RowVersion = Convert.ToBase64String(season.RowVersion) };
    }
}
