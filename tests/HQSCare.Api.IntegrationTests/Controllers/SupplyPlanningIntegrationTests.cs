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

/// <summary>AMENDMENT-v0.14: yield estimate and supply capacity (UC-100); AMENDMENT-v0.9 §7: the delivery schedule (UC-101), through the public API.</summary>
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

    // UC-100, GBR-153: the estimate starts from the previous season, the cooperative sees a range, and MSG-132 compares with its middle.
    [Test]
    public async Task Estimate_StartsFromTheEarlierSeason_AndWarnsOnceWhenCommitmentsGoAboveIt()
    {
        var seed = await SeedAsync();
        var (from, to) = (seed.Today, seed.Today.AddDays(39));

        // Without an estimate nothing is compared, and the capacity names the orchard that has not answered yet.
        using (var empty = await CapacityAsync(seed))
        {
            Assert.That(empty.RootElement.GetProperty("months").GetArrayLength(), Is.Zero);
            Assert.That(empty.RootElement.GetProperty("orchardsWithoutEstimate").EnumerateArray().Select(o => o.GetProperty("memberOrchardId").GetGuid()),
                Is.EqualTo([seed.OrchardId]));
        }
        var firstDay = await AddEarlierSeasonAsync(seed, harvestedKg: 110m, discardedKg: 10m);
        using (var history = await GetAsync(_owner, $"/api/crop-seasons/{seed.SeasonId}/yield-history"))
        {
            var root = history.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("averageKg").GetDecimal(), Is.EqualTo(100m));
                Assert.That(root.GetProperty("seasons").GetArrayLength(), Is.EqualTo(1));
                Assert.That(root.GetProperty("suggestedHarvestFrom").GetString(), Is.EqualTo(Iso(firstDay.AddYears(1))));
            });
        }
        await AssertErrorAsync(await SetYieldAsync(seed, "Same", null, from, null), HttpStatusCode.BadRequest, "CropSeason.ExpectedYieldInvalid");
        // What the system recorded wins over the figure the owner types.
        Assert.That((await SetYieldAsync(seed, "Same", 5_000m, from, to)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using (var season = await GetAsync(_owner, $"/api/crop-seasons/{seed.SeasonId}"))
        {
            var root = season.RootElement;
            Assert.That((root.GetProperty("yieldOutlook").GetString(), root.GetProperty("previousYieldKg").GetDecimal(),
                root.GetProperty("expectedYieldLowKg").GetDecimal(), root.GetProperty("expectedYieldHighKg").GetDecimal()), Is.EqualTo(("Same", 100m, 80m, 130m)));
        }

        // MSG-132: 120 kg against a middle of 100 kg asks for confirmation; the same request with it is stored.
        await AssertErrorAsync(await CommitAsync(seed, 120m, false), HttpStatusCode.Conflict, "OutputCommitment.AboveExpectedYield");
        using var committed = await CommitAsync(seed, 120m, true);
        Assert.That(committed.StatusCode, Is.EqualTo(HttpStatusCode.Created), await committed.Content.ReadAsStringAsync());
    }

    // UC-100: what buyers were promised counts even before any orchard commits; picked fruit no longer counts as supply.
    [Test]
    public async Task Capacity_IsARange_LessWhatIsAlreadyPickedAndWhatBuyersWerePromised()
    {
        var seed = await SeedAsync();
        Assert.That((await SetYieldAsync(seed, "More", 800m, seed.Today, seed.Today.AddDays(9))).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        await AddHarvestAsync(seed.SeasonId, seed.Today, 50m);

        // 800 to 1 300 kg, 50 of them picked. The contract needs 100 kg in ten days and nothing is delivered for it yet.
        using var capacity = await CapacityAsync(seed, seed.Today.AddDays(9));
        var root = capacity.RootElement;
        var orchard = root.GetProperty("orchards").EnumerateArray().Single();
        var answer = root.GetProperty("byDeadline");
        Assert.Multiple(() =>
        {
            Assert.That((orchard.GetProperty("memberOrchardId").GetGuid(), orchard.GetProperty("supplyLowKg").GetDecimal(), orchard.GetProperty("supplyHighKg").GetDecimal(),
                orchard.GetProperty("acceptedKg").GetDecimal()), Is.EqualTo((seed.OrchardId, 750m, 1_250m, 0m)));
            Assert.That((answer.GetProperty("availableLowKg").GetDecimal(), answer.GetProperty("availableHighKg").GetDecimal()), Is.EqualTo((650m, 1_150m)));
            Assert.That(root.GetProperty("months").EnumerateArray().Last().GetProperty("promisedKg").GetDecimal(), Is.EqualTo(100m));
            Assert.That(root.GetProperty("orchardsWithoutEstimate").GetArrayLength(), Is.Zero);
        });

        // A contract for any variety may be served from this one, so it counts when this variety is asked for.
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
                .ExecuteSqlInterpolatedAsync($"UPDATE ContractItems SET VarietyId = NULL WHERE Id = {seed.ItemId}");
        }
        using var anyVariety = await CapacityAsync(seed, seed.Today.AddDays(9));
        Assert.That(anyVariety.RootElement.GetProperty("byDeadline").GetProperty("availableLowKg").GetDecimal(), Is.EqualTo(650m));

        var path = $"/api/supply-capacity?fruitTypeId={seed.FruitTypeId}";
        Assert.That((await _owner.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await _coop.GetAsync($"{path}&deliverBy={Iso(seed.Today.AddDays(-1))}")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ExpectedYield_ForeignOwnerOrStaleVersion_IsRefused()
    {
        var seed = await SeedAsync();
        var (stranger, _) = await LoginAsync(Roles.OrchardOwner);
        using (stranger)
        {
            Assert.That((await stranger.GetAsync($"/api/crop-seasons/{seed.SeasonId}/yield-history")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var response = await stranger.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
                new { outlook = "Same", previousYieldKg = 1m, harvestFrom = Iso(seed.Today), harvestTo = Iso(seed.Today), rowVersion = "AAAAAAAAAAE=" });
            await AssertErrorAsync(response, HttpStatusCode.NotFound, "CropSeason.NotFound");
        }
        using var stale = await _owner.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
            new { outlook = "Same", previousYieldKg = 1m, harvestFrom = Iso(seed.Today), harvestTo = Iso(seed.Today), rowVersion = "AAAAAAAAAAE=" });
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

    // A closed season of the same zone and variety one year earlier. Returns the day of its harvest.
    private async Task<DateOnly> AddEarlierSeasonAsync(Seed seed, decimal harvestedKg, decimal discardedKg)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var current = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seed.SeasonId);
        var lifecycle = await db.VarietyLifecycles.Include(l => l.Stages).ThenInclude(s => s.SeasonalStages).SingleAsync(l => l.Id == current.BaselineLifecycleId);
        var zone = await db.Zones.SingleAsync(z => z.Id == current.ZoneId);
        var start = current.StartDate.AddYears(-1);
        var earlier = CropSeason.Create(zone.Id, current.VarietyId, current.CurrentLifecycleStageId, lifecycle.Id, current.InitialSeasonalStageId, "Earlier season", start,
            baselineLifecycle: lifecycle, zone: zone).Value;
        db.CropSeasons.Add(earlier);
        var day = start.AddDays(40);
        db.HarvestRecords.Add(HarvestRecord.Create(earlier.Id, zone.Id, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "KG", day, harvestedKg, earlier,
            estimatedDiscardedQuantity: discardedKg).Value);
        Assert.That(earlier.CloseSeason(start.AddDays(60), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        await db.SaveChangesAsync();
        return day;
    }

    private async Task AddHarvestAsync(Guid seasonId, DateOnly day, decimal kg)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == seasonId);
        db.HarvestRecords.Add(HarvestRecord.Create(seasonId, season.ZoneId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "KG", day, kg, season).Value);
        await db.SaveChangesAsync();
    }

    private async Task<HttpResponseMessage> SetYieldAsync(Seed seed, string? outlook, decimal? previous, DateOnly? from, DateOnly? to)
    {
        using var season = await GetAsync(_owner, $"/api/crop-seasons/{seed.SeasonId}");
        return await _owner.PutAsJsonAsync($"/api/crop-seasons/{seed.SeasonId}/expected-yield",
            new { outlook, previousYieldKg = previous, harvestFrom = from, harvestTo = to, rowVersion = season.RootElement.GetProperty("rowVersion").GetString() });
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

    private Task<JsonDocument> CapacityAsync(Seed seed, DateOnly? deliverBy = null) => GetAsync(_coop,
        $"/api/supply-capacity?fruitTypeId={seed.FruitTypeId}&varietyId={seed.VarietyId}" + (deliverBy is { } day ? $"&deliverBy={Iso(day)}" : ""));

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
