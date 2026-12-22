using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// FE-02 AMENDMENT-v0.8: registration close (UC-091), allocation response (UC-092) and commitment adjustment (UC-094)
/// through the public API.
/// </summary>
[TestFixture]
[NonParallelizable]
public class Fe02OfferResponseIntegrationTests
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
        Guid ContractId, Guid RequestId, Guid SupplyItemId);

    [Test]
    public async Task RegistrationClose_GatesAllocationAndNewCommitments()
    {
        var s = await SeedAsync("OFFER-CLOSE");
        var commitmentId = await CommitAsync(s, 20m);

        UseToken(s.RepresentativeToken);
        var pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, 10m) };
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview", new { pairs }),
            HttpStatusCode.BadRequest, "ContractAllocation.RegistrationOpen");

        var close = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/close-registration",
            new { rowVersion = await RequestRowVersionAsync(s.RequestId) });
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.OK), await close.Content.ReadAsStringAsync());
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/close-registration",
                new { rowVersion = await RequestRowVersionAsync(s.RequestId) }),
            HttpStatusCode.Conflict, "OrchardSupplyRequest.RegistrationAlreadyClosed");

        UseToken(s.OwnerToken);
        var revise = await _client.PutAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}",
            new { quantity = 25m, notes = (string?)null, reason = "More fruit", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        await AssertErrorAsync(revise, HttpStatusCode.Conflict, "OutputCommitment.RegistrationClosed");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var request = await db.OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == s.RequestId);
        Assert.Multiple(() =>
        {
            Assert.That(request.RegistrationClosedAt, Is.Not.Null);
            Assert.That(request.RegistrationClosedBy, Is.EqualTo(s.RepresentativeId));
        });
    }

    [Test]
    public async Task Allocation_MustBeAcceptedBeforeDelivery_AndAdjustmentLowersCommitment()
    {
        var s = await SeedAsync("OFFER-RESP");
        var commitmentId = await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 10m);

        UseToken(s.OwnerToken);
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, s.SeasonId, s.Owner, s.RepresentativeId,
            HarvestRecordTestData.VietnamToday().AddDays(-1));
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, harvestId, 5m)),
            HttpStatusCode.Conflict, "DeliveryLot.AllocationNotAccepted");

        using var pending = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{s.OrchardId}/allocations?responseStatus=Pending"));
        var allocation = pending.RootElement.EnumerateArray().Single();
        var allocationId = allocation.GetProperty("id").GetGuid();
        Assert.Multiple(() =>
        {
            Assert.That(allocation.GetProperty("allocatedQuantity").GetDecimal(), Is.EqualTo(10m));
            Assert.That(allocation.GetProperty("acceptedQuantity").GetDecimal(), Is.Zero);
            Assert.That(allocation.GetProperty("responseDeadline").GetString(), Is.Not.Null);
        });
        var responsePath = $"/api/orchards/{s.OrchardId}/allocations/{allocationId}/response";
        var rowVersion = allocation.GetProperty("rowVersion").GetString();
        await AssertErrorAsync(await _client.PostAsJsonAsync(responsePath, new { action = "Decline", reason = (string?)null, rowVersion }),
            HttpStatusCode.BadRequest, "ContractAllocation.DeclineReasonRequired");
        var accept = await _client.PostAsJsonAsync(responsePath, new { action = "Accept", reason = (string?)null, rowVersion });
        Assert.That(accept.StatusCode, Is.EqualTo(HttpStatusCode.OK), await accept.Content.ReadAsStringAsync());
        await AssertErrorAsync(await _client.PostAsJsonAsync(responsePath, new { action = "Accept", reason = (string?)null, rowVersion = await AllocationRowVersionAsync(allocationId) }),
            HttpStatusCode.Conflict, "ContractAllocation.ResponseNotPending");

        var lot = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, harvestId, 5m));
        Assert.That(lot.StatusCode, Is.EqualTo(HttpStatusCode.Created), await lot.Content.ReadAsStringAsync());

        var adjustmentPath = $"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}/adjustment-requests";
        await AssertErrorAsync(await _client.PostAsJsonAsync(adjustmentPath,
                new { requestedQuantity = 4m, reason = "Hail damage", rowVersion = await CommitmentRowVersionAsync(commitmentId) }),
            HttpStatusCode.BadRequest, "CommitmentAdjustment.BelowDelivered");
        var requested = await _client.PostAsJsonAsync(adjustmentPath,
            new { requestedQuantity = 8m, reason = "Hail damage", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK), await requested.Content.ReadAsStringAsync());
        await AssertErrorAsync(await _client.PostAsJsonAsync(adjustmentPath,
                new { requestedQuantity = 7m, reason = "Again", rowVersion = await CommitmentRowVersionAsync(commitmentId) }),
            HttpStatusCode.Conflict, "CommitmentAdjustment.PendingExists");

        UseToken(s.RepresentativeToken);
        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/adjustment-requests"));
        var adjustment = list.RootElement.EnumerateArray().Single();
        Assert.That(adjustment.GetProperty("status").GetString(), Is.EqualTo("Pending"));
        var decide = await _client.PostAsJsonAsync($"/api/commitment-adjustments/{adjustment.GetProperty("id").GetGuid()}/decision",
            new { decision = "Approve", note = (string?)null, rowVersion = adjustment.GetProperty("rowVersion").GetString() });
        Assert.That(decide.StatusCode, Is.EqualTo(HttpStatusCode.OK), await decide.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var commitment = await db.OutputCommitments.AsNoTracking().SingleAsync(c => c.Id == commitmentId);
        var stored = await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.Id == allocationId);
        Assert.Multiple(() =>
        {
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(8m));
            Assert.That(stored.AllocatedQuantity, Is.EqualTo(8m));
            Assert.That(stored.AcceptedQuantity, Is.EqualTo(8m));
            Assert.That(stored.ResponseStatus, Is.EqualTo(OfferResponseStatus.Accepted));
        });
    }

    [Test]
    public async Task Job06_RemindsAPendingAllocationOncePerDay_AtMostThreeTimes()
    {
        var s = await SeedAsync("OFFER-JOB");
        await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 10m);
        Guid allocationId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            allocationId = (await db.ContractAllocations.SingleAsync(a => a.MemberOrchardId == s.OrchardId)).Id;
        }
        var today = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        foreach (var day in new[] { today, today, today.AddDays(1), today.AddDays(2), today.AddDays(3) })
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await new HQSCare.Infrastructure.BackgroundJobs.Fe02DeadlineReminderCycleExecutor(db).RunAsync(day, DateTimeOffset.UtcNow, CancellationToken.None);
        }
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reminders = await verifyDb.Notifications.AsNoTracking()
            .Where(n => n.EventType == "AllocationResponseReminder" && n.ReferenceRecordId == allocationId).CountAsync();
        var allocation = await verifyDb.ContractAllocations.AsNoTracking().SingleAsync(a => a.Id == allocationId);
        Assert.Multiple(() =>
        {
            Assert.That(reminders, Is.EqualTo(3));
            Assert.That(allocation.ReminderCount, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task OfferEndpoints_RejectWrongRoleAndForeignOrchard()
    {
        var s = await SeedAsync("OFFER-AUTH");
        UseToken(s.OwnerToken);
        var close = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/close-registration",
            new { rowVersion = await RequestRowVersionAsync(s.RequestId) });
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/allocations")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.That((await _client.GetAsync($"/api/orchards/{s.OrchardId}/allocations")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private async Task<Scenario> SeedAsync(string prefix)
    {
        var (ownerToken, _, _, _, owner) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (representativeToken, _, _, _, representativeId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, owner, prefix);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        var suffix = Guid.NewGuid().ToString("N");
        var contract = OutputContract.Create($"OF-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"OR-{suffix}").Value;
        var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
        request.Publish(day);
        await db.AddRangeAsync(contract, request);
        await db.SaveChangesAsync();
        return new Scenario(ownerToken, owner, representativeToken, representativeId, orchard.Id, zone.Id, season.Id, contract.Id, request.Id, supply.Id);
    }

    private async Task<Guid> CommitAsync(Scenario s, decimal quantity)
    {
        UseToken(s.OwnerToken);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = s.SupplyItemId, quantity, notes = "Offer commitment" } } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
    }

    private async Task CloseAndAllocateAsync(Scenario s, decimal quantity)
    {
        UseToken(s.RepresentativeToken);
        var close = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/close-registration",
            new { rowVersion = await RequestRowVersionAsync(s.RequestId) });
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.OK), await close.Content.ReadAsStringAsync());
        var pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, quantity) };
        var previewResponse = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview", new { pairs });
        Assert.That(previewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await previewResponse.Content.ReadAsStringAsync());
        var preview = await previewResponse.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        var apply = await _client.PutAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations",
            new { pairs, preview!.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(apply.StatusCode, Is.EqualTo(HttpStatusCode.OK), await apply.Content.ReadAsStringAsync());
    }

    private static object LotBody(Scenario s, Guid harvestId, decimal quantity) => new
    {
        lotCode = $"LOT-{Guid.NewGuid():N}", supplyRequestItemId = s.SupplyItemId, cropSeasonId = s.SeasonId, zoneId = s.ZoneId,
        deliveryDate = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
        deliveredQuantity = quantity, deliveryInformation = "Collection point", harvestRecordId = harvestId, confirmAboveAllocation = true,
    };

    private async Task<byte[]> RequestRowVersionAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == id)).RowVersion;
    }

    private async Task<byte[]> CommitmentRowVersionAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.OutputCommitments.AsNoTracking().SingleAsync(c => c.Id == id)).RowVersion;
    }

    private async Task<byte[]> AllocationRowVersionAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.Id == id)).RowVersion;
    }

    private void UseToken(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(status), body);
            Assert.That(body, Does.Contain(errorCode));
        });
    }
}
