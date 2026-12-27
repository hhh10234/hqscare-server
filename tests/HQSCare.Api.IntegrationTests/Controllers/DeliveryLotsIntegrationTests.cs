using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class DeliveryLotsIntegrationTests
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

    [Test]
    public async Task Create_AllocatedSource_RoundTripsInformationAuditAndRecipientJob()
    {
        var (token, _, _, _, actor) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid orchardId;
        Guid zoneId;
        Guid seasonId;
        Guid supplyId;
        Guid contractId;
        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actor, "DELIVERY");
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
            var suffix = Guid.NewGuid().ToString("N");
            var contract = OutputContract.Create($"DL-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"DR-{suffix}").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
            request.Publish(day);
            await db.AddRangeAsync(contract, request);
            await db.SaveChangesAsync();
            orchardId = orchard.Id; zoneId = zone.Id; seasonId = season.Id; supplyId = supply.Id;
            contractId = contract.Id; itemId = item.Id;
        }
        var commitmentResponse = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 20m, notes = "Workflow commitment" } } });
        Assert.That(commitmentResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var commitment = JsonDocument.Parse(await commitmentResponse.Content.ReadAsStringAsync());
        var commitmentId = commitment.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        var commitmentToken = commitment.RootElement.GetProperty("items")[0].GetProperty("rowVersion").GetString();
        var (allocationActorToken, _, _, _, allocationActorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", allocationActorToken);
        var pairs = new[] { new AllocationPair(supplyId, orchardId, 5m) };
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, supplyId);
        var previewResponse = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview", new { pairs });
        Assert.That(previewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preview = await previewResponse.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(preview, Is.Not.Null);
        var allocationResponse = await _client.PutAsJsonAsync($"/api/output-contracts/{contractId}/allocations",
            new { pairs, preview!.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(allocationResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, orchardId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, seasonId, actor, allocationActorId, harvestDate);
        var lotCode = $"LOT-{Guid.NewGuid():N}";
        var response = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/delivery-lots", new
        {
            lotCode,
            supplyRequestItemId = supplyId,
            cropSeasonId = seasonId,
            zoneId,
            harvestRecordId = harvestId,
            deliveryDate = harvestDate.AddDays(1),
            deliveredQuantity = 10m,
            deliveryInformation = "Orchard collection point",
            confirmAboveAllocation = true
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lotId = created.RootElement.GetProperty("id").GetGuid();
        Assert.That(created.RootElement.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
        var detailResponse = await _client.GetAsync(response.Headers.Location);
        Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailText = await detailResponse.Content.ReadAsStringAsync();
        using var detail = JsonDocument.Parse(detailText);
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("lotCode").GetString(), Is.EqualTo(lotCode));
            Assert.That(detail.RootElement.GetProperty("deliveryInformation").GetString(), Is.EqualTo("Orchard collection point"));
            Assert.That(detail.RootElement.GetProperty("deliveredQuantity").GetDecimal(), Is.EqualTo(10m));
            Assert.That(detail.RootElement.GetProperty("phiAssessment").GetProperty("status").GetString(), Is.EqualTo("Compliant"));
            Assert.That(detailText, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice").And.Not.Contain("Private Buyer"));
        });
        using var verification = _factory.Services.CreateScope();
        var verifyDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == lotId && h.Action == "Create"), Is.EqualTo(1));
        Assert.That(await verifyDb.HarvestRecords.Where(h => h.Id == harvestId).Select(h => h.TotalHarvestedQuantity).SingleAsync(), Is.EqualTo(100m), "A delivery never changes the harvest.");
        Assert.That(await verifyDb.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={lotId} AND EventKind='DeliveryRecorded'").SingleAsync(), Is.EqualTo(1));
        var listResponse = await _client.GetAsync($"/api/delivery-lots?orchardId={orchardId}&pageSize=1");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var page = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.That(page.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
        var tokenBeforeInspection = detail.RootElement.GetProperty("rowVersion").GetString();
        var inspectBody = new
        {
            rowVersion = tokenBeforeInspection,
            acceptedQuantity = 8m,
            rejectedQuantity = 2m,
            qualityResult = "Partial acceptance",
            rejectionReason = "Bruising",
            returnedQuantity = 2m
        };
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        Assert.That((await _client.GetAsync($"/api/delivery-lots/{lotId}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var foreignPage = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots?orchardId={orchardId}")))
        {
            Assert.That(foreignPage.RootElement.GetProperty("items").GetArrayLength(), Is.Zero);
        }
        var (htxToken, _, _, _, inspector) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        var receipt = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion = tokenBeforeInspection, receivedQuantity = 10m });
        Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.OK), await receipt.Content.ReadAsStringAsync());
        using (var receiptJson = JsonDocument.Parse(await receipt.Content.ReadAsStringAsync()))
        {
            inspectBody = inspectBody with { rowVersion = receiptJson.RootElement.GetProperty("rowVersion").GetString() };
        }
        var inspectionResponses = await Task.WhenAll(_client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody),
            _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody));
        Assert.That(inspectionResponses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
        var inspectedResponse = inspectionResponses.Single(r => r.StatusCode == HttpStatusCode.OK);
        Assert.That(inspectedResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspectedResponse.Content.ReadAsStringAsync());
        using var inspected = JsonDocument.Parse(await inspectedResponse.Content.ReadAsStringAsync());
        Assert.That(inspected.RootElement.GetProperty("acceptedQuantity").GetDecimal(), Is.EqualTo(8m));
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody)).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var reinspect = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody with
        { rowVersion = inspected.RootElement.GetProperty("rowVersion").GetString() });
        Assert.That(reinspect.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await reinspect.Content.ReadAsStringAsync(), Does.Contain("DeliveryLot.InvalidStatusForInspection"));
        var persisted = await verifyDb.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        Assert.That(persisted.InspectedBy, Is.EqualTo(inspector));
        Assert.That(persisted.AcceptedQuantity + persisted.RejectedQuantity, Is.EqualTo(persisted.DeliveredQuantity));
        Assert.That(await verifyDb.Notifications.CountAsync(n => n.ReferenceRecordId == lotId && n.EventType == "DeliveryInspected"), Is.EqualTo(1));
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == lotId), Is.EqualTo(3));
        using var fulfillment = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment/summary?itemId={itemId}"));
        var totals = fulfillment.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(totals.GetProperty("totalDelivered").GetDecimal(), Is.EqualTo(10m));
            Assert.That(totals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
            Assert.That(totals.GetProperty("totalRejected").GetDecimal(), Is.EqualTo(2m));
            Assert.That(totals.GetProperty("pendingInspectionQuantity").GetDecimal(), Is.Zero);
            Assert.That(totals.GetProperty("remainingQuantity").GetDecimal(), Is.EqualTo(92m));
        });
        var today = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        Guid pendingId;
        using (var reservationScope = _factory.Services.CreateScope())
        {
            var reservationDb = reservationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var supplementary = SupplementaryRequest.Create(itemId, orchardId, 92m, today, today.AddDays(-1), 8m, 100m,
                "Expired request with pending QC").Value;
            reservationDb.SupplementaryRequests.Add(supplementary);
            await reservationDb.SaveChangesAsync();
            var source = await reservationScope.ServiceProvider.GetRequiredService<HQSCare.Application.Features.DeliveryLots.IDeliveryMutationContext>()
                .LoadSourceAsync(orchardId, supplyId, seasonId, zoneId, null, supplementary.Id, actor, contractId, CancellationToken.None);
            Assert.That(source.IsSuccess, Is.True);
            var s = source.Value;
            var pending = DeliveryLot.Create($"PENDING-{Guid.NewGuid():N}", orchardId, supplyId, seasonId, zoneId, today,
                92m, TimeProvider.System.GetUtcNow(), s.Season, s.Zone, s.Contract, s.SupplyItem, s.ContractItem,
                "Pending supplementary delivery", s.Allocation, supplementary.Id, supplementary).Value;
            reservationDb.DeliveryLots.Add(pending);
            await reservationDb.SaveChangesAsync();
            pendingId = pending.Id;
        }
        var supplementaryPath = $"/api/output-contracts/{contractId}/items/{itemId}/supplementary-requests";
        var supplementBody = new
        {
            recipients = new[] { new { memberOrchardId = orchardId, additionalQuantity = 1m } },
            deliveryDeadline = today.AddDays(1),
            responseInformation = "Replacement request",
            notes = (string?)null
        };
        var reserved = await _client.PostAsJsonAsync(supplementaryPath, supplementBody);
        Assert.That(reserved.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await reserved.Content.ReadAsStringAsync(), Does.Contain("SupplementaryRequest.QuantityExceedsRemaining"));
        using (var rejectionScope = _factory.Services.CreateScope())
        {
            var rejectionDb = rejectionScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pending = await rejectionDb.DeliveryLots.SingleAsync(l => l.Id == pendingId);
            Assert.That(pending.Receive(92m, "Test weighing", TimeProvider.System.GetUtcNow(), inspector).IsSuccess, Is.True);
            Assert.That(pending.Inspect(0m, 92m, "Rejected", TimeProvider.System.GetUtcNow(), inspector,
                rejectionReason: "Quality failure", disposition: new RejectionDisposition(0m, 92m, 0m, null)).IsSuccess, Is.True);
            await rejectionDb.SaveChangesAsync();
        }
        var released = await _client.PostAsJsonAsync(supplementaryPath, supplementBody);
        Assert.That(released.StatusCode, Is.EqualTo(HttpStatusCode.Created), "Only finished QC may release the pending reservation.");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var contributionsText = await _client.GetStringAsync($"/api/orchards/{orchardId}/supply-contributions?itemId={itemId}");
        using var contributions = JsonDocument.Parse(contributionsText);
        Assert.That(contributions.RootElement.GetProperty("items")[0].GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
        Assert.That(contributionsText, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice"));
        // AMENDMENT-v0.8 F6: once the allocation is accepted the commitment can no longer be withdrawn.
        var withdraw = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/output-commitments/{commitmentId}/withdraw",
            new { rowVersion = commitmentToken, reason = "Workflow withdrawal" });
        Assert.That(withdraw.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await withdraw.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.AllocationAccepted"));
        using var withdrawnContributions = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{orchardId}/supply-contributions?itemId={itemId}"));
        var ownerTotals = withdrawnContributions.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(ownerTotals.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(20m));
            Assert.That(ownerTotals.GetProperty("totalAllocated").GetDecimal(), Is.EqualTo(5m));
            Assert.That(ownerTotals.GetProperty("totalDelivered").GetDecimal(), Is.EqualTo(102m));
            Assert.That(ownerTotals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
            Assert.That(ownerTotals.GetProperty("totalRejected").GetDecimal(), Is.EqualTo(94m));
            Assert.That(ownerTotals.GetProperty("pendingInspectionQuantity").GetDecimal(), Is.Zero);
        });
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        using var htxContributions = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment?itemId={itemId}&orchardId={orchardId}"));
        var htxTotals = htxContributions.RootElement.GetProperty("items")[0];
        Assert.That(htxTotals.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(20m));
        Assert.That(htxTotals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
        using var finalSummary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment/summary?itemId={itemId}"));
        Assert.That(finalSummary.RootElement.GetProperty("items")[0].GetProperty("remainingQuantity").GetDecimal(), Is.EqualTo(92m));
    }

    [Test]
    public async Task Create_AnonymousOrRepresentative_IsDenied()
    {
        var path = $"/api/orchards/{Guid.NewGuid()}/delivery-lots";
        Assert.That((await _client.PostAsJsonAsync(path, new { })).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.That((await _client.PostAsJsonAsync(path, new { })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
