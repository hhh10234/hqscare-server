using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>AMENDMENT-v0.9 §6, §7: expected yield and supply capacity (UC-100) and the delivery schedule (UC-101) through the public API.</summary>
[TestFixture]
[NonParallelizable]
public sealed class SupplyPlanningIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _coop = null!;
    private HttpClient _owner = null!;
    private Guid _ownerId;

    [SetUp]
    public async Task SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        (_coop, _) = await LoginAsync(Roles.CooperativeRepresentative);
        (_owner, _ownerId) = await LoginAsync(Roles.OrchardOwner);
    }

    [TearDown]
    public async Task TearDown()
    {
        _coop.Dispose();
        _owner.Dispose();
        await _factory.DisposeAsync();
    }

    private sealed record Seed(Guid OrchardId, Guid SeasonId, Guid FruitTypeId, Guid VarietyId, Guid ContractId, Guid ItemId, Guid SupplyItemId, DateOnly Today);

    [Test]
    public async Task ExpectedYield_FeedsCapacity_AndWarnsOnceWhenCommitmentsGoAboveIt()
    {
        var seed = await SeedAsync();
        var from = new DateOnly(seed.Today.Year, seed.Today.Month, 1).AddMonths(1);
        var to = from.AddMonths(1).AddDays(-1);

        // Without an estimate nothing is compared and the capacity says so.
        using (var empty = await CapacityAsync(seed, from, to))
        {
            Assert.That(empty.RootElement.GetProperty("hasExpectedYield").GetBoolean(), Is.False);
        }
        await AssertErrorAsync(await SetYieldAsync(seed, 100m, from, null), HttpStatusCode.BadRequest, "CropSeason.ExpectedYieldInvalid");
        Assert.That((await SetYieldAsync(seed, 100m, from, to)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using (var season = await GetAsync(_owner, $"/api/crop-seasons/{seed.SeasonId}"))
        {
            Assert.That(season.RootElement.GetProperty("expectedYieldKg").GetDecimal(), Is.EqualTo(100m));
        }

        // MSG-132: 120 kg against an expected yield of 100 kg asks for confirmation; the same request with it is stored.
        await AssertErrorAsync(await CommitAsync(seed, 120m, false), HttpStatusCode.Conflict, "OutputCommitment.AboveExpectedYield");
        using var committed = await CommitAsync(seed, 120m, true);
        Assert.That(committed.StatusCode, Is.EqualTo(HttpStatusCode.Created), await committed.Content.ReadAsStringAsync());

        using var capacity = await CapacityAsync(seed, seed.Today, to);
        var months = capacity.RootElement.GetProperty("months").EnumerateArray().ToArray();
        var orchard = months.SelectMany(m => m.GetProperty("orchards").EnumerateArray()).First();
        Assert.Multiple(() =>
        {
            Assert.That(months.Sum(m => m.GetProperty("expectedKg").GetDecimal()), Is.EqualTo(100m));
            Assert.That(months.Sum(m => m.GetProperty("committedKg").GetDecimal()), Is.EqualTo(120m));
            Assert.That(months.Sum(m => m.GetProperty("availableKg").GetDecimal()), Is.EqualTo(-20m));
            Assert.That(orchard.GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(seed.OrchardId));
        });
        Assert.That((await _owner.GetAsync($"/api/supply-capacity?fruitTypeId={seed.FruitTypeId}&from={Iso(from)}&to={Iso(to)}")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await _coop.GetAsync($"/api/supply-capacity?fruitTypeId={seed.FruitTypeId}&from={Iso(from)}&to={Iso(from.AddMonths(24))}")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ExpectedYield_ForeignOwnerOrStaleVersion_IsRefused()
    {
        var seed = await SeedAsync();
        var (stranger, _) = await LoginAsync(Roles.OrchardOwner);
        using (stranger)
        {
            using var response = await stranger.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
                new { expectedYieldKg = 1m, harvestFrom = Iso(seed.Today), harvestTo = Iso(seed.Today), rowVersion = "AAAAAAAAAAE=" });
            await AssertErrorAsync(response, HttpStatusCode.NotFound, "CropSeason.NotFound");
        }
        using var stale = await _owner.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
            new { expectedYieldKg = 1m, harvestFrom = Iso(seed.Today), harvestTo = Iso(seed.Today), rowVersion = "AAAAAAAAAAE=" });
        await AssertErrorAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
    }

    [Test]
    public async Task DeliverySchedule_IsStoredTrackedAndRemindedWhenLate()
    {
        var seed = await SeedAsync();
        await AssertErrorAsync(await ScheduleAsync(seed, (60m, 2), (30m, 10)), HttpStatusCode.BadRequest, "ContractItem.ScheduleQuantityMismatch");
        await AssertErrorAsync(await ScheduleAsync(seed, (60m, 10), (40m, 2)), HttpStatusCode.BadRequest, "ContractItem.ScheduleDeadlineInvalid");
        using var stored = await ScheduleAsync(seed, (60m, 2), (40m, 10));
        Assert.That(stored.StatusCode, Is.EqualTo(HttpStatusCode.OK), await stored.Content.ReadAsStringAsync());
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ContractItems SET QuantityDeliveredToBuyer = 75 WHERE Id = {seed.ItemId}");
        }
        using (var detail = await GetAsync(_coop, $"/api/output-contracts/{seed.ContractId}"))
        {
            var tranches = detail.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("deliveryTranches").EnumerateArray()
                .Select(t => (t.GetProperty("quantity").GetDecimal(), t.GetProperty("shippedQuantity").GetDecimal()));
            Assert.That(tranches, Is.EqualTo([(60m, 60m), (40m, 15m)]));
        }
        await AssertErrorAsync(await ScheduleAsync(seed, (50m, 2), (50m, 10)), HttpStatusCode.Conflict, "ContractItem.TrancheLocked");
        using var changed = await ScheduleAsync(seed, (60m, 2), (20m, 5), (20m, 10));
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await changed.Content.ReadAsStringAsync());

        // Day 6: tranche 1 is covered by the 75 shipped, tranche 2 (up to 80) is late, tranche 3 is not due.
        for (var run = 0; run < 2; run++)
        {
            using var job = _factory.Services.CreateScope();
            await new SupplyDeadlineReminderCycleExecutor(job.ServiceProvider.GetRequiredService<ApplicationDbContext>())
                .RunAsync(seed.Today.AddDays(6), DateTimeOffset.UtcNow, CancellationToken.None);
        }
        using var verify = _factory.Services.CreateScope();
        var notices = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.AsNoTracking()
            .Where(n => n.EventType == "DeliveryTrancheOverdue" && n.ReferenceRecordId == seed.ItemId).ToListAsync();
        Assert.That(notices.Select(n => n.UserId), Is.Unique);
        Assert.That(notices.Select(n => n.Content), Is.Not.Empty.And.All.StartsWith("Delivery tranche 2 of contract "));
    }

    private async Task<(HttpClient Client, Guid UserId)> LoginAsync(string role)
    {
        var client = _factory.CreateClient();
        var (token, _, _, _, id) = await client.CreateAndLoginUserAsync(_factory, role);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
    }

    private async Task<Seed> SeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, _, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _ownerId, "PLAN");
        var today = TimeProvider.System.GetVietnamToday();
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var contract = OutputContract.Create($"PL-{suffix}", "Private Buyer", today, today.AddMonths(2)).Value;
        var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1_000m, today.AddDays(10), variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"PR-{suffix}").Value;
        var supply = request.AddItem(item.Id, 200m, "Grade A", today.AddDays(1), today.AddDays(10), 900m).Value;
        Assert.That(request.Publish(today).IsSuccess, Is.True);
        await db.AddRangeAsync(contract, request);
        await db.SaveChangesAsync();
        return new Seed(orchard.Id, season.Id, variety.FruitTypeId, variety.Id, contract.Id, item.Id, supply.Id, today);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<HttpResponseMessage> SetYieldAsync(Seed seed, decimal? yield, DateOnly? from, DateOnly? to)
    {
        using var season = await GetAsync(_owner, $"/api/crop-seasons/{seed.SeasonId}");
        return await _owner.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
            new { expectedYieldKg = yield, harvestFrom = from, harvestTo = to, rowVersion = season.RootElement.GetProperty("rowVersion").GetString() });
    }

    private Task<HttpResponseMessage> CommitAsync(Seed seed, decimal quantity, bool confirm) =>
        _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = seed.SupplyItemId, quantity } }, confirmAboveExpectedYield = confirm });

    private async Task<HttpResponseMessage> ScheduleAsync(Seed seed, params (decimal Quantity, int Days)[] tranches)
    {
        using var detail = await GetAsync(_coop, $"/api/output-contracts/{seed.ContractId}");
        return await _coop.PutAsJsonAsync($"/api/output-contracts/{seed.ContractId}/items/{seed.ItemId}/delivery-schedule", new
        {
            rowVersion = detail.RootElement.GetProperty("rowVersion").GetString(), tranches = tranches.Select(t => new { quantity = t.Quantity, deadline = Iso(seed.Today.AddDays(t.Days)) })
        });
    }

    private Task<JsonDocument> CapacityAsync(Seed seed, DateOnly from, DateOnly to) =>
        GetAsync(_coop, $"/api/supply-capacity?fruitTypeId={seed.FruitTypeId}&varietyId={seed.VarietyId}&from={Iso(from)}&to={Iso(to)}");

    private static async Task<JsonDocument> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return JsonDocument.Parse(text);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code), text);
    }
}
