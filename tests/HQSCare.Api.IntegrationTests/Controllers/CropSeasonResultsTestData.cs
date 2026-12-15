using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class CropSeasonResultsTestData
{
    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string ResultsUrl(Guid seasonId) => $"/api/crop-seasons/{seasonId}/results";

    public static async Task<CropSeasonProductionResultsResponse> GetResultsAsync(HttpClient client, Guid seasonId)
    {
        var url = ResultsUrl(seasonId);
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<CropSeasonProductionResultsResponse>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    public static async Task<Guid> SeedHarvestAsync(
        CustomWebApplicationFactory factory,
        Guid seasonId,
        string unitCode,
        decimal enteredQuantity,
        DateOnly harvestDate,
        decimal? discardedKg,
        IReadOnlyList<(Guid GradeId, decimal QuantityKg)> lines)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var season = await db.CropSeasons
            .Include(s => s.Zone)
            .SingleAsync(s => s.Id == seasonId);

        var unit = await EnsureUnitAsync(db, unitCode, unitCode);

        var gradeIds = lines.Select(l => l.GradeId).Distinct().ToList();
        var grades = await db.HarvestGrades
            .Where(g => gradeIds.Contains(g.Id))
            .ToListAsync();

        var gradeBreakdowns = lines
            .Select(l => (grades.Single(g => g.Id == l.GradeId), l.QuantityKg))
            .ToList();

        var recordRes = HarvestRecord.Create(
            season.Id,
            season.ZoneId,
            unit.Id,
            unit.Code,
            harvestDate,
            enteredQuantity,
            season,
            discardedKg,
            gradeBreakdowns);

        Assert.That(recordRes.IsSuccess, Is.True, $"HarvestRecord.Create must succeed: {recordRes.Error?.Description}");
        var record = recordRes.Value;
        db.HarvestRecords.Add(record);
        await db.SaveChangesAsync();
        return record.Id;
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

    public static async Task SeedRevenueAsync(
        CustomWebApplicationFactory factory,
        Guid seasonId,
        decimal amount,
        DateOnly transactionDate)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var season = await db.CropSeasons
            .Include(s => s.Zone)
            .SingleAsync(s => s.Id == seasonId);

        var revRes = RevenueTransaction.Create(
            season.Id,
            season.ZoneId,
            RevenueSource.Other,
            amount,
            transactionDate,
            season);

        Assert.That(revRes.IsSuccess, Is.True, $"RevenueTransaction.Create must succeed: {revRes.Error?.Description}");
        db.RevenueTransactions.Add(revRes.Value);
        await db.SaveChangesAsync();
    }

    public static async Task CloseSeasonAsync(
        CustomWebApplicationFactory factory,
        Guid seasonId,
        DateOnly endDate)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var season = await db.CropSeasons
            .Include(s => s.Stages)
            .SingleAsync(s => s.Id == seasonId);

        var closeRes = season.CloseSeason(endDate, allTasksFinishedOrCancelled: true);
        Assert.That(closeRes.IsSuccess, Is.True, $"CloseSeason must succeed: {closeRes.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static DateTimeOffset VietnamMorning(DateOnly day) =>
        new(day.ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(7));
}
