using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class HarvestRecordTestData
{
    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string HarvestsUrl(Guid seasonId) => $"/api/crop-seasons/{seasonId}/harvests";

    public static string HarvestUrl(Guid seasonId, Guid recordId) => HarvestsUrl(seasonId) + $"/{recordId}";

    // Vietnam has no daylight saving, so UTC+7 matches the server rule.
    public static DateOnly VietnamToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    public sealed record SeededHarvest(
        Guid OrchardId,
        Guid VarietyId,
        Guid ZoneId,
        Guid SeasonId,
        DateOnly SeasonStartDate,
        Guid KgUnitId,
        Guid TaUnitId,
        Guid TanUnitId,
        Guid GradeAId,
        Guid GradeBId);

    public static async Task<SeededHarvest> SeedAsync(CustomWebApplicationFactory factory, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "HR");

        var kgUnit = await EnsureUnitAsync(db, "KG", "Kilogram");
        var taUnit = await EnsureUnitAsync(db, "TA", "Ta");
        var tanUnit = await EnsureUnitAsync(db, "TAN", "Tan");

        var gradeARes = HarvestGrade.Create(orchard.Id, variety.Id, "Grade A", 1);
        Assert.That(gradeARes.IsSuccess, Is.True, $"Create grade A must succeed: {gradeARes.Error?.Description}");
        var gradeBRes = HarvestGrade.Create(orchard.Id, variety.Id, "Grade B", 2);
        Assert.That(gradeBRes.IsSuccess, Is.True, $"Create grade B must succeed: {gradeBRes.Error?.Description}");

        db.HarvestGrades.Add(gradeARes.Value);
        db.HarvestGrades.Add(gradeBRes.Value);
        await db.SaveChangesAsync();

        return new SeededHarvest(
            orchard.Id,
            variety.Id,
            zone.Id,
            season.Id,
            season.StartDate,
            kgUnit.Id,
            taUnit.Id,
            tanUnit.Id,
            gradeARes.Value.Id,
            gradeBRes.Value.Id);
    }

    private static async Task<Unit> EnsureUnitAsync(ApplicationDbContext db, string code, string name)
    {
        var normalized = Unit.NormalizeCode(code);
        var existing = await db.Units.FirstOrDefaultAsync(u => u.Code == normalized);
        if (existing is not null)
        {
            return existing;
        }

        var unit = Unit.Create(code, name);
        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return unit;
    }

    public static async Task<Guid> SeedUnitAsync(CustomWebApplicationFactory factory, bool inactive)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var unit = Unit.Create($"X{suffix}", $"Unit {suffix}");
        if (inactive)
        {
            var res = unit.Retire();
            Assert.That(res.IsSuccess, Is.True, $"Unit retire must succeed: {res.Error?.Description}");
        }

        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return unit.Id;
    }

    public static Task<Guid> SeedGradeAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid varietyId,
        string name,
        int order,
        bool retired = false) =>
        HarvestGradeTestData.SeedGradeAsync(factory, orchardId, varietyId, name, order, retired);

    public static async Task RetireGradeAsync(CustomWebApplicationFactory factory, Guid gradeId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var grade = await db.HarvestGrades.SingleAsync(g => g.Id == gradeId);
        var res = grade.Retire();
        Assert.That(res.IsSuccess, Is.True, $"Grade retire must succeed: {res.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static async Task CloseSeasonAsync(CustomWebApplicationFactory factory, Guid seasonId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == seasonId);
        var res = season.CloseSeason(VietnamToday(), allTasksFinishedOrCancelled: true);
        Assert.That(res.IsSuccess, Is.True, $"Close season must succeed: {res.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static async Task<(HarvestRecord? Record, IReadOnlyList<ChangeHistory> History)> ReloadAsync(
        CustomWebApplicationFactory factory,
        Guid recordId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var record = await db.HarvestRecords
            .AsNoTracking()
            .Include(r => r.GradeQuantities)
            .SingleOrDefaultAsync(r => r.Id == recordId);

        var history = await db.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityType == "HarvestRecord" && h.EntityId == recordId)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .ToListAsync();

        return (record, history);
    }

    public static async Task<(int Records, int GradeLines, int Histories)> CountWritesAsync(
        CustomWebApplicationFactory factory,
        Guid seasonId,
        Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var records = await db.HarvestRecords
            .AsNoTracking()
            .CountAsync(r => r.CropSeasonId == seasonId);

        var gradeLines = await db.HarvestGradeQuantities
            .AsNoTracking()
            .CountAsync(q => q.HarvestRecord!.CropSeasonId == seasonId);

        var histories = await db.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityType == "HarvestRecord" && h.ChangedBy == ownerId);

        return (records, gradeLines, histories);
    }

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid seasonId, object body) =>
        client.PostAsJsonAsync(HarvestsUrl(seasonId), body, JsonOptions);

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid seasonId, Guid recordId, object body) =>
        client.PutAsJsonAsync(HarvestUrl(seasonId, recordId), body, JsonOptions);

    public static async Task<Guid> ReadCreatedIdAsync(HttpResponseMessage response)
    {
        var dto = await response.Content.ReadFromJsonAsync<RecordHarvestResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
        return dto.Id;
    }

    public static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    public static object RecordBody(
        SeededHarvest s,
        DateOnly? date = null,
        decimal entered = 500m,
        Guid? unitId = null,
        decimal? discardedKg = 20m,
        object[]? lines = null) =>
        new
        {
            harvestDate = date ?? VietnamToday().AddDays(-1),
            measurementUnitId = unitId ?? s.KgUnitId,
            enteredQuantity = entered,
            estimatedDiscardedQuantityKg = discardedKg,
            gradeQuantities = lines ??
            [
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            ]
        };
}
