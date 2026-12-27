using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// Negative and isolation paths for UC-027 allocation, UC-028 delivery recording and UC-029 inspection
/// that the compound workflow tests do not cover.
/// </summary>
[TestFixture]
[NonParallelizable]
public class Fe02NegativePathIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client?.Dispose();
        if (_factory is not null) { await _factory.DisposeAsync(); }
    }

    private sealed record Scenario(
        string OwnerToken, Guid Owner, string RepresentativeToken, Guid RepresentativeId, Guid OrchardId, Guid ZoneId, Guid SeasonId,
        Guid ContractId, Guid ItemId, Guid SupplyItemId);

    /// <summary>
    /// Seeds an owner orchard hierarchy and a published supply request without any allocation.
    /// </summary>
    private async Task<Scenario> SeedAsync(string prefix)
    {
        var (ownerToken, _, _, _, owner) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (representativeToken, _, _, _, representativeId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, owner, prefix);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        var suffix = Guid.NewGuid().ToString("N");
        var contract = OutputContract.Create($"NC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"NR-{suffix}").Value;
        var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
        request.Publish(day);
        await db.AddRangeAsync(contract, request);
        await db.SaveChangesAsync();
        return new Scenario(ownerToken, owner, representativeToken, representativeId, orchard.Id, zone.Id, season.Id, contract.Id, item.Id, supply.Id);
    }

    /// <summary>
    /// Commits as the owner and applies an allocation as the representative through the public API.
    /// </summary>
    private async Task AllocateAsync(Scenario s, decimal quantity)
    {
        UseToken(s.OwnerToken);
        var commitment = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = s.SupplyItemId, quantity, notes = "Negative path commitment" } } });
        Assert.That(commitment.StatusCode, Is.EqualTo(HttpStatusCode.Created), await commitment.Content.ReadAsStringAsync());
        UseToken(s.RepresentativeToken);
        var pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, quantity) };
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, s.SupplyItemId);
        var previewResponse = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview", new { pairs });
        Assert.That(previewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await previewResponse.Content.ReadAsStringAsync());
        var preview = await previewResponse.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        var apply = await _client.PutAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations",
            new { pairs, preview!.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(apply.StatusCode, Is.EqualTo(HttpStatusCode.OK), await apply.Content.ReadAsStringAsync());
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);
    }

    /// <summary>
    /// Records a delivery lot as the owner and returns its ID and row version.
    /// </summary>
    private async Task<(Guid Id, string RowVersion)> DeliverAsync(Scenario s, decimal quantity)
    {
        UseToken(s.OwnerToken);
        var harvestId = await SeedDeliverableHarvestAsync(s);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots",
            LotBody(s, $"LOT-{Guid.NewGuid():N}", quantity, harvestId: harvestId));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (created.RootElement.GetProperty("id").GetGuid(), created.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private Task<Guid> SeedDeliverableHarvestAsync(Scenario s) =>
        PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, s.SeasonId, s.Owner, s.RepresentativeId,
            HarvestRecordTestData.VietnamToday().AddDays(-1));

    private static object LotBody(Scenario s, string lotCode, decimal quantity, Guid? seasonId = null, Guid? zoneId = null,
        Guid? harvestId = null) => new
    {
        lotCode, supplyRequestItemId = s.SupplyItemId, cropSeasonId = seasonId ?? s.SeasonId, zoneId = zoneId ?? s.ZoneId,
        deliveryDate = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
        deliveredQuantity = quantity, deliveryInformation = "Collection point", harvestRecordId = harvestId ?? Guid.NewGuid(),
        confirmAboveAllocation = true,
    };

    private void UseToken(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private async Task<int> CountLotsAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.DeliveryLots.CountAsync(l => l.MemberOrchardId == orchardId);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(status), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain(errorCode));
        });
    }

    [Test]
    public async Task CreateLot_WithoutAllocationOrSupplement_Returns400NotEligibleAndWritesNothing()
    {
        var s = await SeedAsync("NOALLOC");
        UseToken(s.OwnerToken);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots",
            LotBody(s, $"LOT-{Guid.NewGuid():N}", 5m, harvestId: await SeedDeliverableHarvestAsync(s)));
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "DeliveryLot.OrchardNotEligibleForDelivery");
        Assert.That(await CountLotsAsync(s.OrchardId), Is.Zero);
    }

    [Test]
    public async Task CreateLot_ForeignOrchardSeasonAndZone_Returns404AndWritesNothing()
    {
        var s = await SeedAsync("ORIGIN");
        await AllocateAsync(s, 10m);
        var (_, _, _, _, stranger) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        Guid foreignSeason;
        Guid foreignZone;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, stranger, "FOREIGN");
            foreignSeason = season.Id;
            foreignZone = zone.Id;
        }
        UseToken(s.OwnerToken);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots",
            LotBody(s, $"LOT-{Guid.NewGuid():N}", 5m, foreignSeason, foreignZone));
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), body);
        Assert.That(body, Does.Contain("DeliveryLot.NotFound"), "Another orchard season or zone must look absent.");
        Assert.That(body, Does.Not.Contain("FOREIGN"), "The error must not echo the other orchard's data.");
        Assert.That(await CountLotsAsync(s.OrchardId), Is.Zero);
        using var after = _factory.Services.CreateScope();
        Assert.That(await after.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories
            .AnyAsync(h => h.EntityType == "DeliveryLot" && h.NewValues!.Contains(s.OrchardId.ToString())), Is.False);
    }

    [Test]
    public async Task CreateLot_ForeignOwnerPath_Returns404()
    {
        var s = await SeedAsync("PATHOWN");
        await AllocateAsync(s, 10m);
        var (strangerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        UseToken(strangerToken);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, $"LOT-{Guid.NewGuid():N}", 5m));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), await response.Content.ReadAsStringAsync());
        Assert.That(await CountLotsAsync(s.OrchardId), Is.Zero);
    }

    [Test]
    public async Task CreateLot_DuplicateLotCode_Returns409WithoutSecondLot()
    {
        var s = await SeedAsync("DUPCODE");
        await AllocateAsync(s, 10m);
        UseToken(s.OwnerToken);
        var code = $"LOT-{Guid.NewGuid():N}";
        var harvestId = await SeedDeliverableHarvestAsync(s);
        var first = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, code, 2m, harvestId: harvestId));
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created), await first.Content.ReadAsStringAsync());
        var second = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, code, 2m, harvestId: harvestId));
        var body = await second.Content.ReadAsStringAsync();
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), body);
        Assert.That(body, Does.Contain("Common.UniqueConstraintViolation"));
        Assert.That(second.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await CountLotsAsync(s.OrchardId), Is.EqualTo(1));
    }

    [Test]
    public async Task CreateLot_NonPositiveQuantity_Returns400()
    {
        var s = await SeedAsync("ZEROQTY");
        await AllocateAsync(s, 10m);
        UseToken(s.OwnerToken);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, $"LOT-{Guid.NewGuid():N}", 0m));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await response.Content.ReadAsStringAsync());
        Assert.That(await CountLotsAsync(s.OrchardId), Is.Zero);
    }

    [Test]
    public async Task Inspect_MassImbalanceMissingReasonOrBlankResult_Return400AndKeepLotReceived()
    {
        var s = await SeedAsync("INSPECTNEG");
        await AllocateAsync(s, 10m);
        var (lotId, deliveredVersion) = await DeliverAsync(s, 10m);
        UseToken(s.RepresentativeToken);
        var path = $"/api/delivery-lots/{lotId}/inspect";

        // AMENDMENT-v0.7 §A2: a lot that has not been weighed cannot be inspected.
        await AssertErrorAsync(await _client.PostAsJsonAsync(path, new
        {
            rowVersion = deliveredVersion, acceptedQuantity = 10m, rejectedQuantity = 0m, qualityResult = "Good",
        }), HttpStatusCode.BadRequest, "DeliveryLot.InvalidStatusForInspection");
        var receipt = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion = deliveredVersion, receivedQuantity = 10m });
        Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.OK), await receipt.Content.ReadAsStringAsync());
        string rowVersion;
        using (var receiptJson = JsonDocument.Parse(await receipt.Content.ReadAsStringAsync()))
        {
            rowVersion = receiptJson.RootElement.GetProperty("rowVersion").GetString()!;
        }

        await AssertErrorAsync(await _client.PostAsJsonAsync(path, new
        {
            rowVersion, acceptedQuantity = 8m, rejectedQuantity = 1m, qualityResult = "Partial", rejectionReason = "Bruising",
        }), HttpStatusCode.BadRequest, "DeliveryLot.MassConservationViolation");

        await AssertErrorAsync(await _client.PostAsJsonAsync(path, new
        {
            rowVersion, acceptedQuantity = 8m, rejectedQuantity = 2m, qualityResult = "Partial", rejectionReason = (string?)null, returnedQuantity = 2m,
        }), HttpStatusCode.BadRequest, "DeliveryLot.RejectionReasonRequired");

        var blank = await _client.PostAsJsonAsync(path, new
        {
            rowVersion, acceptedQuantity = 10m, rejectedQuantity = 0m, qualityResult = " ", rejectionReason = (string?)null,
        });
        Assert.That(blank.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await blank.Content.ReadAsStringAsync());

        var negative = await _client.PostAsJsonAsync(path, new
        {
            rowVersion, acceptedQuantity = -1m, rejectedQuantity = 11m, qualityResult = "Bad", rejectionReason = "x",
        });
        Assert.That(negative.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await negative.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
            Assert.That(lot.InspectedBy, Is.Null);
        });
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == lotId), Is.EqualTo(2), "Only the creation and receipt audits may exist.");
        Assert.That(await db.Notifications.CountAsync(n => n.ReferenceRecordId == lotId && n.EventType == "DeliveryInspected"), Is.Zero);
    }

    [Test]
    public async Task Inspect_UnknownLot_Returns404()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        UseToken(token);
        var response = await _client.PostAsJsonAsync($"/api/delivery-lots/{Guid.NewGuid()}/inspect", new
        {
            rowVersion = Convert.ToBase64String(new byte[8]), acceptedQuantity = 1m, rejectedQuantity = 0m, qualityResult = "Ok",
        });
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "DeliveryLot.NotFound");
    }

    [Test]
    public async Task AllocationPreview_UnknownContract_Returns404AndNegativeQuantity_Returns400()
    {
        var s = await SeedAsync("ALLOCNEG");
        UseToken(s.RepresentativeToken);
        var unknown = await _client.PostAsJsonAsync($"/api/output-contracts/{Guid.NewGuid()}/allocations/preview",
            new { pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, 1m) } });
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), await unknown.Content.ReadAsStringAsync());

        var negative = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview",
            new { pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, -1m) } });
        Assert.That(negative.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await negative.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ContractAllocations.AnyAsync(a => a.SupplyRequestItemId == s.SupplyItemId), Is.False);
    }

    [Test]
    public async Task AllocationPreview_OrchardOutsideSupplyRequest_Returns404()
    {
        var s = await SeedAsync("ALLOCORCH");
        UseToken(s.RepresentativeToken);
        var response = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview",
            new { pairs = new[] { new AllocationPair(s.SupplyItemId, Guid.NewGuid(), 1m) } });
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), body);
        Assert.That(body, Does.Contain("ContractAllocation.NotFound"));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }
}
