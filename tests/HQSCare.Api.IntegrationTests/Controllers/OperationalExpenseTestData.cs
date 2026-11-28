using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class OperationalExpenseTestData
{
    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string ExpensesUrl(Guid orchardId) =>
        $"/api/orchards/{orchardId}/operational-expenses";

    public static string ExpenseUrl(Guid orchardId, Guid expenseId) =>
        $"/api/orchards/{orchardId}/operational-expenses/{expenseId}";

    public static async Task<Guid> SeedZoneAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        string zoneName = "Expense Zone")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var polygon = MonitoringReportingTestHelpers.CreatePolygon(106.1, 10.1, 106.2, 10.2);
        var zoneLegacyCode = ($"Z_{Guid.NewGuid():N}"[..10]).Trim().ToUpperInvariant();
        var zone = Zone.Create(orchardId, zoneName, polygon);
        await db.Zones.AddAsync(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        await db.SaveChangesAsync();
        return zone.Id;
    }

    public static async Task<(Guid OrchardId, Guid ZoneId, Guid SeasonId, string ZoneName, string SeasonName)> SeedOrchardWithSeasonAsync(
        CustomWebApplicationFactory factory,
        Guid ownerId,
        bool closed = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var (orchard, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "EXP");
        if (closed)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var closeRes = season.CloseSeason(today, allTasksFinishedOrCancelled: true);
            Assert.That(closeRes.IsSuccess, Is.True, $"CloseSeason must succeed: {closeRes.Error?.Description}");
            await db.SaveChangesAsync();
        }

        return (orchard.Id, zone.Id, season.Id, zone.ZoneName, season.SeasonName);
    }

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, Guid orchardId, object body)
    {
        return await client.PostAsJsonAsync(ExpensesUrl(orchardId), body, JsonOptions);
    }

    public static async Task<(OperationalExpense Expense, IReadOnlyList<ChangeHistory> History)> ReloadAsync(
        CustomWebApplicationFactory factory,
        Guid expenseId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var expense = await db.OperationalExpenses
            .AsNoTracking()
            .SingleAsync(e => e.Id == expenseId);

        var history = await db.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityType == "OperationalExpense" && h.EntityId == expenseId)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .ToListAsync();

        return (expense, history);
    }

    public static async Task<(int Expenses, int Histories)> CountWritesAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var expenses = await db.OperationalExpenses
            .AsNoTracking()
            .CountAsync(e => e.MemberOrchardId == orchardId);

        var histories = await db.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityType == "OperationalExpense" && h.ChangedBy == ownerId);

        return (expenses, histories);
    }

    public static async Task<Guid> ReadCreatedIdAsync(HttpResponseMessage response)
    {
        var dto = await response.Content.ReadFromJsonAsync<CreateOperationalExpenseResponseDto>(JsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
        return dto.Id;
    }
}
