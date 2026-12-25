using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class FulfillmentSummaryIntegrationTests
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now = TimeProvider.System.GetUtcNow();
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory(timeProvider: new FixedClock());
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Summary_Anonymous_Returns401()
    {
        var response = await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Summary_OwnerRole_Returns403()
    {
        await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedContractAsync();
        var response = await _client.GetAsync($"/api/output-contracts/{seeded.ContractId}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Summary_MissingContract_Returns404()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var response = await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(problem!.Extensions["errorCode"]!.ToString(), Is.EqualTo("OutputContract.NotFound"));
            Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
        });
    }

    [Test]
    public async Task Summary_EmptyFulfillment_ReturnsIndependentTotals()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var (contractId, itemId, unitId, token) = await SeedContractAsync();
        var response = await _client.GetAsync($"/api/output-contracts/{contractId}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var summary = await response.Content.ReadFromJsonAsync<FulfillmentSummaryResponse>(_json);
        Assert.That(summary, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(summary!.ContractId, Is.EqualTo(contractId));
            Assert.That(summary.RowVersion, Is.EqualTo(token));
            Assert.That(summary.Items, Has.Count.EqualTo(1));
            Assert.That(summary.Items[0].ContractItemId, Is.EqualTo(itemId));
            Assert.That(summary.Items[0].UnitId, Is.EqualTo(unitId));
            Assert.That(summary.Items[0].RequiredQuantity, Is.EqualTo(100m));
            Assert.That(summary.Items[0].TotalCommitted, Is.Zero);
            Assert.That(summary.Items[0].TotalAllocated, Is.Zero);
            Assert.That(summary.Items[0].TotalDelivered, Is.Zero);
            Assert.That(summary.Items[0].TotalAccepted, Is.Zero);
            Assert.That(summary.Items[0].TotalRejected, Is.Zero);
            Assert.That(summary.Items[0].PendingInspectionQuantity, Is.Zero);
            Assert.That(summary.Items[0].RemainingQuantity, Is.EqualTo(100m));
        });
        var repeatedResponse = await _client.GetAsync($"/api/output-contracts/{contractId}/fulfillment/summary");
        Assert.That(repeatedResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var repeated = await repeatedResponse.Content.ReadFromJsonAsync<FulfillmentSummaryResponse>(_json);
        Assert.That(repeated!.RowVersion, Is.EqualTo(token));
        using var read = _factory.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AsNoTracking().AnyAsync(x => x.EntityId == contractId), Is.False);
        var persistedToken = await db.OutputContracts
            .AsNoTracking().Where(x => x.Id == contractId).Select(x => x.RowVersion).SingleAsync();
        Assert.That(persistedToken, Is.EqualTo(token));
    }

    [Test]
    public async Task Summary_ForeignItem_Returns404()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var first = await SeedContractAsync();
        var second = await SeedContractAsync();
        var response = await _client.GetAsync($"/api/output-contracts/{first.ContractId}/fulfillment/summary?itemId={second.ItemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem!.Extensions["errorCode"]!.ToString(), Is.EqualTo("OutputContract.NotFound"));
    }

    [Test]
    public async Task Summary_SeededQuantities_UsesAcceptedOnlyAndDoesNotMultiply()
    {
        var (token, _, _, _, representativeId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid contractId;
        Guid firstId;
        Guid secondId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, representativeId, "FULFILLMENT");
            var box = Unit.Create($"BOX-{Guid.NewGuid():N}", "Summary Boxes");
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var day = clock.GetVietnamToday().AddDays(-1);
            var now = clock.GetUtcNow();
            var created = OutputContract.Create($"CQ-{Guid.NewGuid():N}", "Private Buyer", day, day.AddMonths(1));
            Assert.That(created.IsSuccess, Is.True);
            var contract = created.Value;
            var first = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 100m, 10m, day, variety.Id);
            var second = contract.AddItem(variety.FruitTypeId, box.Id, "Grade B", 10m, 10m, day.AddDays(1), variety.Id);
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);
            contractId = contract.Id;
            firstId = first.Value.Id;
            secondId = second.Value.Id;
            var requestResult = OrchardSupplyRequest.Create(contract.Id, $"RQ-{Guid.NewGuid():N}");
            Assert.That(requestResult.IsSuccess, Is.True);
            var request = requestResult.Value;
            var supply = request.AddItem(firstId, 100m, "Grade A", day, day);
            Assert.That(supply.IsSuccess, Is.True);
            var allocation = ContractAllocation.Create(orchard.Id, supply.Value.Id, 80m, day);
            var active = OutputCommitment.Create(orchard.Id, supply.Value.Id, 20m, day, now, day);
            Assert.That(allocation.IsSuccess && active.IsSuccess, Is.True);
            await db.AddRangeAsync(box, contract, request, allocation.Value, active.Value);
            await db.SaveChangesAsync();
            db.Entry(active.Value).Property(x => x.DeletedAt).CurrentValue = now;
            await db.SaveChangesAsync();
            var next = OutputCommitment.Create(orchard.Id, supply.Value.Id, 25m, day, now, day);
            Assert.That(next.IsSuccess, Is.True);
            db.OutputCommitments.Add(next.Value);
            var inspected = DeliveryLot.Create($"QC-{Guid.NewGuid():N}", orchard.Id, supply.Value.Id, season.Id, zone.Id,
                day, 40m, now, season, zone, contract, supply.Value, first.Value, "Orchard collection point", allocation.Value);
            var pending = DeliveryLot.Create($"PD-{Guid.NewGuid():N}", orchard.Id, supply.Value.Id, season.Id, zone.Id,
                day, 10m, now, season, zone, contract, supply.Value, first.Value, "Orchard collection point", allocation.Value);
            Assert.That(inspected.IsSuccess && pending.IsSuccess, Is.True);
            Assert.That(inspected.Value.Receive(40m, null, now, representativeId).IsSuccess, Is.True);
            Assert.That(inspected.Value.Inspect(30m, 10m, "Partial acceptance", now, representativeId, rejectionReason: "Bruising",
                disposition: new RejectionDisposition(0m, 10m, 0m, null)).IsSuccess, Is.True);
            await db.AddRangeAsync(inspected.Value, pending.Value);
            await db.SaveChangesAsync();
        }
        var response = await _client.GetAsync($"/api/output-contracts/{contractId}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var summary = await response.Content.ReadFromJsonAsync<FulfillmentSummaryResponse>(_json);
        Assert.That(summary, Is.Not.Null);
        var firstResult = summary!.Items.Single(x => x.ContractItemId == firstId);
        var secondResult = summary.Items.Single(x => x.ContractItemId == secondId);
        Assert.Multiple(() =>
        {
            Assert.That(summary.Items, Has.Count.EqualTo(2));
            Assert.That(firstResult.TotalCommitted, Is.EqualTo(25m));
            Assert.That(firstResult.TotalAllocated, Is.EqualTo(80m));
            Assert.That(firstResult.TotalDelivered, Is.EqualTo(50m));
            Assert.That(firstResult.TotalAccepted, Is.EqualTo(30m));
            Assert.That(firstResult.TotalRejected, Is.EqualTo(10m));
            Assert.That(firstResult.PendingInspectionQuantity, Is.EqualTo(10m));
            Assert.That(firstResult.RemainingQuantity, Is.EqualTo(70m));
            Assert.That(firstResult.IsOverdue, Is.True);
            Assert.That(secondResult.UnitId, Is.Not.EqualTo(firstResult.UnitId));
            Assert.That(secondResult.RemainingQuantity, Is.EqualTo(10m));
            Assert.That(secondResult.IsOverdue, Is.False);
        });
    }

    private async Task LoginAsync(string role)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<(Guid ContractId, Guid ItemId, Guid UnitId, byte[] Token)> SeedContractAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var fruit = FruitType.Create($"Summary fruit {suffix}");
        var unit = Unit.Create($"US-{suffix}", $"Summary unit {suffix}");
        var day = new DateOnly(2026, 11, 16);
        var created = OutputContract.Create($"CS-{suffix}", "Private Buyer", day, day.AddMonths(1));
        Assert.That(created.IsSuccess, Is.True);
        var contract = created.Value;
        var added = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 10000m, day.AddDays(5));
        Assert.That(added.IsSuccess, Is.True);
        await db.AddRangeAsync(fruit, unit, contract);
#if !NAME_KEY_DROP
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FS-{suffix}");
#endif
        await db.SaveChangesAsync();
        return (contract.Id, added.Value.Id, unit.Id, contract.RowVersion);
    }
}
