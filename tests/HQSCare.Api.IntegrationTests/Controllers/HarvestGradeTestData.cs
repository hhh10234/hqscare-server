using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class HarvestGradeTestData
{
    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string GradesUrl(Guid orchardId, Guid varietyId) =>
        $"/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades";

    public static string GradeUrl(Guid orchardId, Guid varietyId, Guid gradeId) =>
        GradesUrl(orchardId, varietyId) + $"/{gradeId}";

    public static string RetireUrl(Guid orchardId, Guid varietyId, Guid gradeId) =>
        GradeUrl(orchardId, varietyId, gradeId) + "/retire";

    public static string DeleteUrl(Guid orchardId, Guid varietyId, Guid gradeId, string rowVersionBase64) =>
        GradeUrl(orchardId, varietyId, gradeId) + "?rowVersion=" + Uri.EscapeDataString(rowVersionBase64);

    public sealed record SeededOrchard(Guid OrchardId, Guid VarietyId, Guid ZoneId, Guid SeasonId, Guid UnitId);

    public static async Task<SeededOrchard> SeedOrchardAsync(CustomWebApplicationFactory factory, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "HG");
        return new SeededOrchard(orchard.Id, variety.Id, zone.Id, season.Id, unit.Id);
    }

    public static async Task<Guid> SeedVarietyAsync(CustomWebApplicationFactory factory, bool active = true)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var fruitType = FruitType.Create($"Fruit {suffix}");
        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).SetLegacyCatalogCode("Code", $"FT_{suffix}"[..10]);
        var variety = Variety.Create(fruitType.Id, $"Variety {suffix}");
        if (!active)
        {
            var retireRes = variety.Retire();
            Assert.That(retireRes.IsSuccess, Is.True, $"Variety retire must succeed: {retireRes.Error?.Description}");
        }

        db.Varieties.Add(variety);
        db.Entry(variety).SetLegacyCatalogCode("Code", $"VR_{suffix}"[..10]);
        await db.SaveChangesAsync();
        return variety.Id;
    }

    public static async Task RetireVarietyAsync(CustomWebApplicationFactory factory, Guid varietyId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var variety = await db.Varieties.SingleAsync(v => v.Id == varietyId);
        var retireRes = variety.Retire();
        Assert.That(retireRes.IsSuccess, Is.True, $"Variety retire must succeed: {retireRes.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static async Task<Guid> SeedGradeAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid varietyId,
        string name,
        int order,
        bool retired = false,
        string? description = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var gradeRes = HarvestGrade.Create(orchardId, varietyId, name, order, description);
        Assert.That(gradeRes.IsSuccess, Is.True, $"Create grade must succeed: {gradeRes.Error?.Description}");
        var grade = gradeRes.Value;
        if (retired)
        {
            var retireRes = grade.Retire();
            Assert.That(retireRes.IsSuccess, Is.True, $"Retire grade must succeed: {retireRes.Error?.Description}");
        }

        db.HarvestGrades.Add(grade);
        await db.SaveChangesAsync();
        return grade.Id;
    }

    public static async Task MarkGradeUsedAsync(CustomWebApplicationFactory factory, SeededOrchard seeded, Guid gradeId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seeded.SeasonId);
        var grade = await db.HarvestGrades.SingleAsync(g => g.Id == gradeId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var recordResult = HarvestRecord.Create(
            seeded.SeasonId,
            seeded.ZoneId,
            seeded.UnitId,
            "KG",
            today,
            100m,
            season,
            gradeBreakdowns: [(grade, 50m)]);
        Assert.That(recordResult.IsSuccess, Is.True, $"Create harvest record must succeed: {recordResult.Error?.Description}");
        db.HarvestRecords.Add(recordResult.Value);
        await db.SaveChangesAsync();
    }

    public static async Task<(HarvestGrade? Grade, IReadOnlyList<ChangeHistory> History)> ReloadAsync(
        CustomWebApplicationFactory factory,
        Guid gradeId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var grade = await db.HarvestGrades
            .AsNoTracking()
            .SingleOrDefaultAsync(g => g.Id == gradeId);

        var history = await db.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityType == "HarvestGrade" && h.EntityId == gradeId)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .ToListAsync();

        return (grade, history);
    }

    public static async Task<(int Grades, int Histories)> CountWritesAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var grades = await db.HarvestGrades
            .AsNoTracking()
            .CountAsync(g => g.MemberOrchardId == orchardId);

        var histories = await db.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityType == "HarvestGrade" && h.ChangedBy == ownerId);

        return (grades, histories);
    }

    public static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    public static async Task<Guid> ReadCreatedIdAsync(HttpResponseMessage response)
    {
        var dto = await response.Content.ReadFromJsonAsync<CreateHarvestGradeResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
        return dto.Id;
    }
}
