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
public class OfferResponseIntegrationTests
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
        // GBR-140: an existing commitment can no longer be withdrawn either; declining the allocation stays possible (UC-092).
        var withdraw = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}/withdraw",
            new { reason = "Leaving", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        await AssertErrorAsync(withdraw, HttpStatusCode.Conflict, "OutputCommitment.RegistrationClosed");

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

    // UC-028 step 2: the orchard chooses what to deliver for from its allocations, so each one carries the quantities already
    // delivered and accepted, and whether its contract still takes deliveries.
    [Test]
    public async Task OrchardAllocations_CarryDeliveredAndAcceptedQuantities_UntilTheContractEnds()
    {
        var s = await SeedAsync("OFFER-QTY");
        await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 20m);
        UseToken(s.OwnerToken);
        var before = await SingleAllocationAsync(s.OrchardId);
        var accept = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/allocations/{before.GetProperty("id").GetGuid()}/response",
            new { action = "Accept", reason = (string?)null, rowVersion = before.GetProperty("rowVersion").GetString() });
        Assert.That(accept.StatusCode, Is.EqualTo(HttpStatusCode.OK), await accept.Content.ReadAsStringAsync());
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, s.SeasonId, s.Owner, s.RepresentativeId,
            HarvestRecordTestData.VietnamToday().AddDays(-1));
        var lotId = await CreateLotAsync(s, harvestId, 5m);
        await CreateLotAsync(s, harvestId, 3m, cancelled: true);

        UseToken(s.RepresentativeToken);
        var received = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt",
            new { receivedQuantity = 5m, rowVersion = await LotRowVersionAsync(lotId), weighingNote = (string?)null });
        Assert.That(received.StatusCode, Is.EqualTo(HttpStatusCode.OK), await received.Content.ReadAsStringAsync());
        var inspected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", new
        {
            rowVersion = await LotRowVersionAsync(lotId), acceptedQuantity = 4m, rejectedQuantity = 1m, qualityResult = "Good",
            rejectionReason = "Bruised", downgradedQuantity = 0m, returnedQuantity = 1m, destroyedQuantity = 0m
        });
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspected.Content.ReadAsStringAsync());

        UseToken(s.OwnerToken);
        var open = await SingleAllocationAsync(s.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(before.GetProperty("deliveredQuantity").GetDecimal(), Is.Zero);
            Assert.That(open.GetProperty("acceptedQuantity").GetDecimal(), Is.EqualTo(20m));
            Assert.That(open.GetProperty("deliveredQuantity").GetDecimal(), Is.EqualTo(5m));
            Assert.That(open.GetProperty("inspectedAcceptedQuantity").GetDecimal(), Is.EqualTo(4m));
            Assert.That(open.GetProperty("contractOpen").GetBoolean(), Is.True);
        });

        UseToken(s.RepresentativeToken);
        var closed = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/close-short", new
        {
            rowVersion = await ContractRowVersionAsync(s.ContractId), reason = "Buyer ended the agreement", handoverDate = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
            finalUploadIds = Array.Empty<Guid>(), primaryFinalUploadId = (Guid?)null, uploadRowVersions = new Dictionary<string, string>()
        });
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await closed.Content.ReadAsStringAsync());
        UseToken(s.OwnerToken);
        Assert.That((await SingleAllocationAsync(s.OrchardId)).GetProperty("contractOpen").GetBoolean(), Is.False);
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
            await new HQSCare.Infrastructure.BackgroundJobs.SupplyDeadlineReminderCycleExecutor(db).RunAsync(day, DateTimeOffset.UtcNow, CancellationToken.None);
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

    // B2, B3, B6 (AMENDMENT-v0.9 §8): closing the request early neither blocks the allocation nor a later adjustment request,
    // and the orchard sees the price it is asked to accept.
    [Test]
    public async Task ClosedRequest_StillAllowsAllocationAndAdjustment()
    {
        var s = await SeedAsync("OFFER-EARLY", 20_000m);
        var commitmentId = await CommitAsync(s, 20m);
        UseToken(s.RepresentativeToken);
        var closed = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/close", new { rowVersion = await RequestRowVersionAsync(s.RequestId), reason = "Enough supply" });
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await closed.Content.ReadAsStringAsync());
        await AllocateAsync(s, 10m);

        UseToken(s.OwnerToken);
        using var pending = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{s.OrchardId}/allocations?responseStatus=Pending"));
        var allocation = pending.RootElement.EnumerateArray().Single();
        Assert.That(allocation.GetProperty("memberPurchasePrice").GetDecimal(), Is.EqualTo(20_000m));
        var accept = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/allocations/{allocation.GetProperty("id").GetGuid()}/response",
            new { action = "Accept", reason = (string?)null, rowVersion = allocation.GetProperty("rowVersion").GetString() });
        Assert.That(accept.StatusCode, Is.EqualTo(HttpStatusCode.OK), await accept.Content.ReadAsStringAsync());
        var requested = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}/adjustment-requests",
            new { requestedQuantity = 8m, reason = "Hail damage", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK), await requested.Content.ReadAsStringAsync());
    }

    // C1, B7: a lower price lets an orchard leave before its first delivery although it accepted the allocation, and it is reminded until it answers.
    [Test]
    public async Task ChangedTerms_AfterAcceptedAllocation_RemindThenWithdrawClearsTheAllocation()
    {
        var s = await SeedAsync("OFFER-TERMS", 20_000m);
        var commitmentId = await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 10m);
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);

        UseToken(s.OwnerToken);
        var withdrawPath = $"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}/withdraw";
        await AssertErrorAsync(await _client.PostAsJsonAsync(withdrawPath, new { reason = "Leaving", rowVersion = await CommitmentRowVersionAsync(commitmentId) }),
            HttpStatusCode.Conflict, "OutputCommitment.AllocationAccepted");

        UseToken(s.RepresentativeToken);
        var change = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/changes", new
        {
            rowVersion = await RequestRowVersionAsync(s.RequestId), reason = "Market price fell", items = new[] { new { id = s.SupplyItemId, memberPurchasePrice = 15_000m } }
        });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());
        var today = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        foreach (var day in new[] { today, today, today.AddDays(1), today.AddDays(2), today.AddDays(3) })
        {
            using var job = _factory.Services.CreateScope();
            await new HQSCare.Infrastructure.BackgroundJobs.SupplyDeadlineReminderCycleExecutor(job.ServiceProvider.GetRequiredService<ApplicationDbContext>())
                .RunAsync(day, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        UseToken(s.OwnerToken);
        var withdrawn = await _client.PostAsJsonAsync(withdrawPath, new { reason = "Price too low", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        Assert.That(withdrawn.StatusCode, Is.EqualTo(HttpStatusCode.OK), await withdrawn.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var allocation = await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.MemberOrchardId == s.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(allocation.AllocatedQuantity, Is.Zero);
            Assert.That(allocation.AcceptedQuantity, Is.Zero);
        });
        Assert.That(await db.Notifications.AsNoTracking().CountAsync(n => n.EventType == "CommitmentReconfirmationReminder" && n.UserId == s.Owner), Is.EqualTo(3));
    }

    // GBR-142: a pending adjustment ends with the commitment or the contract it belongs to, so the cooperative has nothing left to decide.
    [TestCase(true)]
    [TestCase(false)]
    public async Task PendingAdjustment_EndsWithTheCommitmentOrTheContract(bool withdraw)
    {
        var s = await SeedAsync("OFFER-ADJ-END", 20_000m);
        var commitmentId = await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 20m);
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);
        UseToken(s.OwnerToken);
        var commitmentPath = $"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}";
        var asked = await _client.PostAsJsonAsync(commitmentPath + "/adjustment-requests",
            new { requestedQuantity = 10m, reason = "Storm", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        Assert.That(asked.StatusCode, Is.EqualTo(HttpStatusCode.OK), await asked.Content.ReadAsStringAsync());
        UseToken(s.RepresentativeToken);
        HttpResponseMessage ended;
        if (withdraw)
        {
            var change = await _client.PostAsJsonAsync($"/api/supply-requests/{s.RequestId}/changes", new
            {
                rowVersion = await RequestRowVersionAsync(s.RequestId), reason = "Market price fell", items = new[] { new { id = s.SupplyItemId, memberPurchasePrice = 15_000m } }
            });
            Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());
            UseToken(s.OwnerToken);
            ended = await _client.PostAsJsonAsync(commitmentPath + "/withdraw", new { reason = "Price too low", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
            UseToken(s.RepresentativeToken);
        }
        else
        {
            ended = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/cancel", new { rowVersion = await ContractRowVersionAsync(s.ContractId), reason = "Buyer left" });
        }
        Assert.That(ended.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ended.Content.ReadAsStringAsync());

        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/adjustment-requests"));
        var adjustment = list.RootElement.EnumerateArray().Single();
        Assert.That(adjustment.GetProperty("status").GetString(), Is.EqualTo("Cancelled"));
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/commitment-adjustments/{adjustment.GetProperty("id").GetGuid()}/decision",
            new { decision = "Approve", rowVersion = adjustment.GetProperty("rowVersion").GetString() }), HttpStatusCode.Conflict,
            withdraw ? "CommitmentAdjustment.NotPending" : "OutputContract.ContractNotOpen");
        using var scope = _factory.Services.CreateScope();
        var id = adjustment.GetProperty("id").GetGuid();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories.CountAsync(h => h.EntityId == id && h.Action == "StatusChange"), Is.EqualTo(1));
    }

    // B5: declining finishes a supplementary request; correcting an open one asks the orchard again.
    [Test]
    public async Task SupplementaryRequest_CorrectionAsksAgain_AndDeclineCloses()
    {
        var s = await SeedAsync("OFFER-SUPP", 20_000m);
        UseToken(s.RepresentativeToken);
        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            itemId = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractItems.AsNoTracking().SingleAsync(i => i.OutputContractId == s.ContractId)).Id;
        }
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        var created = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/items/{itemId}/supplementary-requests", new
        {
            recipients = new[] { new { memberOrchardId = s.OrchardId, additionalQuantity = 10m } }, deliveryDeadline = day.AddDays(8), responseInformation = "Warehouse"
        });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        await OfferTestData.AcceptPendingSupplementaryAsync(_factory.Services, s.OrchardId);

        var (id, version, _, _) = await SupplementaryAsync(s);
        var corrected = await _client.PutAsJsonAsync($"/api/output-contracts/{s.ContractId}/supplementary-requests/{id}", new
        {
            additionalQuantity = 15m, deliveryDeadline = day.AddDays(8), responseInformation = "Warehouse", notes = (string?)null, expectedVersion = version, reason = "More needed"
        });
        Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await corrected.Content.ReadAsStringAsync());
        var latest = await SupplementaryAsync(s);
        Assert.That(latest.Response, Is.EqualTo("Pending"));
        Assert.That(await OwnerNoticesAsync(s, "SupplementaryChanged"),
            Is.EqualTo((string[])[$"The supplementary request to your orchard has changed: 15 KG to deliver by {day.AddDays(8):dd/MM/yyyy}. Please respond within 2 days."]));

        // The orchard answers what it has read: an answer to the terms before the correction is refused.
        UseToken(s.OwnerToken);
        var answerPath = $"/api/orchards/{s.OrchardId}/supplementary-requests/{id}/response";
        await AssertErrorAsync(await _client.PostAsJsonAsync(answerPath, new { action = "Accept", reason = (string?)null, rowVersion = version }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        var declined = await _client.PostAsJsonAsync(answerPath, new { action = "Decline", reason = "No more fruit", rowVersion = latest.Version });
        Assert.That(declined.StatusCode, Is.EqualTo(HttpStatusCode.OK), await declined.Content.ReadAsStringAsync());
        var (_, _, status, response) = await SupplementaryAsync(s);
        Assert.That((status, response), Is.EqualTo(("Closed", "Declined")));
    }

    [Test]
    public async Task SupplementaryRequest_ClosedByTheCooperative_TellsTheOrchard()
    {
        var s = await SeedAsync("OFFER-SUPC", 20_000m);
        UseToken(s.RepresentativeToken);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        var created = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/items/{await ContractItemIdAsync(s)}/supplementary-requests", new
        {
            recipients = new[] { new { memberOrchardId = s.OrchardId, additionalQuantity = 10m } }, deliveryDeadline = day.AddDays(8), responseInformation = "Warehouse"
        });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        var (id, version, _, _) = await SupplementaryAsync(s);
        var closed = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/supplementary-requests/{id}/close", new { expectedVersion = version, reason = "Private reason" });
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await closed.Content.ReadAsStringAsync());
        Assert.That(await OwnerNoticesAsync(s, "SupplementaryClosed"),
            Is.EqualTo((string[])["The cooperative has closed its supplementary request to your orchard; no more fruit is needed for it."]));
    }

    // GBR-141: the plan shows an unanswered quota as expired, and applying it again asks the orchard for two more days.
    [Test]
    public async Task ExpiredAllocation_CanBeOfferedAgainWithTheSameQuantity()
    {
        var s = await SeedAsync("OFFER-AGAIN");
        await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 10m);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractAllocations.Where(a => a.MemberOrchardId == s.OrchardId)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.ResponseDeadline, day.AddDays(-1)));
        }
        Assert.That((await ContractAllocationsAsync(s)).Single().GetProperty("responseExpired").GetBoolean(), Is.True);

        await AllocateAsync(s, 10m);
        var again = (await ContractAllocationsAsync(s)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(again.GetProperty("responseStatus").GetString(), Is.EqualTo("Pending"));
            Assert.That(again.GetProperty("responseExpired").GetBoolean(), Is.False);
            Assert.That(again.GetProperty("responseDeadline").GetString(), Is.EqualTo(day.AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        });
        Assert.That(await OwnerNoticesAsync(s, "AllocationOffered"), Has.Length.EqualTo(2));

        // Applying the plan once more changes nothing while the orchard may still answer.
        await AllocateAsync(s, 10m);
        Assert.That(await OwnerNoticesAsync(s, "AllocationOffered"), Has.Length.EqualTo(2));
    }

    // UC-027: one contract item may be asked for in several supply requests, and a quota may exist without a commitment. The plan
    // needs each quota on its own, otherwise the sum of one row would be sent again for the other.
    [Test]
    public async Task ContractAllocations_ListEachSupplyRequestSeparately_EvenWithoutACommitment()
    {
        var s = await SeedAsync("OFFER-PLAN");
        await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 20m);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        var itemId = await ContractItemIdAsync(s);
        Guid secondItem;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var second = OrchardSupplyRequest.Create(s.ContractId, $"OR2-{Guid.NewGuid():N}").Value;
            secondItem = second.AddItem(itemId, 80m, "Grade A", day, day.AddDays(10), null).Value.Id;
            second.Publish(day);
            second.CloseRegistration(s.RepresentativeId, DateTimeOffset.UtcNow);
            db.Add(second);
            await db.SaveChangesAsync();
        }
        await AllocateAsync(s with { SupplyItemId = secondItem }, 30m);

        var rows = (await ContractAllocationsAsync(s)).ToDictionary(r => r.GetProperty("supplyRequestItemId").GetGuid());
        Assert.Multiple(() =>
        {
            Assert.That(rows.Keys, Is.EquivalentTo((Guid[])[s.SupplyItemId, secondItem]));
            Assert.That(rows[s.SupplyItemId].GetProperty("allocatedQuantity").GetDecimal(), Is.EqualTo(20m));
            Assert.That(rows[secondItem].GetProperty("allocatedQuantity").GetDecimal(), Is.EqualTo(30m));
            Assert.That(rows[secondItem].GetProperty("contractItemId").GetGuid(), Is.EqualTo(itemId));
            Assert.That(rows[secondItem].GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(s.OrchardId));
            Assert.That(rows[secondItem].GetProperty("deliveredQuantity").GetDecimal(), Is.Zero);
        });

        Assert.That((await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/allocations")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        UseToken(s.OwnerToken);
        Assert.That((await _client.GetAsync($"/api/output-contracts/{s.ContractId}/allocations")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    // UC-025 Step 6.1, UC-026 Step 2.1 (GBR-27, GBR-28): a commitment is only a promise.
    [Test]
    public async Task Commitment_DoesNotCreateAnAllocation_AndAnEmptySummaryIsZero()
    {
        var s = await SeedAsync("OFFER-PROMISE");
        UseToken(s.RepresentativeToken);
        using (var empty = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/commitments/summary")))
        {
            Assert.That(empty.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("totalCommitted").GetDecimal(), Is.Zero);
        }
        using (var none = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/commitments")))
        {
            Assert.That(none.RootElement.GetProperty("items").GetArrayLength(), Is.Zero);
        }

        await CommitAsync(s, 20m);
        UseToken(s.RepresentativeToken);
        using var summary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/commitments/summary"));
        using var scope = _factory.Services.CreateScope();
        Assert.That(summary.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(20m));
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractAllocations.AnyAsync(a => a.SupplyRequestItemId == s.SupplyItemId), Is.False);
    }

    // UC-092 Steps 3.1 and 5 (MSG-111, GBR-135): the cooperative is told to reallocate; the reason of the orchard stays out of the notice.
    [Test]
    public async Task Allocation_Declined_FreesTheOrchardAndTellsTheCooperative()
    {
        var s = await SeedAsync("OFFER-DECLINE");
        await CommitAsync(s, 10m);
        await CloseAndAllocateAsync(s, 10m);
        UseToken(s.OwnerToken);
        using var pending = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{s.OrchardId}/allocations?responseStatus=Pending"));
        var allocation = pending.RootElement.EnumerateArray().Single();
        var allocationId = allocation.GetProperty("id").GetGuid();
        var declined = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/allocations/{allocationId}/response",
            new { action = "Decline", reason = "Private trouble at home", rowVersion = allocation.GetProperty("rowVersion").GetString() });
        Assert.That(declined.StatusCode, Is.EqualTo(HttpStatusCode.OK), await declined.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.Id == allocationId);
        var notice = await db.Notifications.AsNoTracking().FirstAsync(n => n.UserId == s.RepresentativeId && n.EventType == "AllocationDeclined" && n.ReferenceRecordId == allocationId);
        Assert.Multiple(() =>
        {
            Assert.That((stored.ResponseStatus, stored.AcceptedQuantity), Is.EqualTo((OfferResponseStatus.Declined, 0m)));
            Assert.That(notice.Content, Does.Contain("please reallocate").And.Not.Contain("Private trouble"));
        });
    }

    // UC-027 Step 6.1 (GBR-27, GBR-93): an accepted warning allows more than the commitment, and the commitment stays as it was.
    [Test]
    public async Task Allocation_AboveTheCommitment_KeepsTheCommitment()
    {
        var s = await SeedAsync("OFFER-ABOVE");
        var commitmentId = await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 30m);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var allocation = await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.SupplyRequestItemId == s.SupplyItemId);
        Assert.Multiple(() => Assert.That(allocation.AllocatedQuantity, Is.EqualTo(30m)));
        Assert.That(await db.OutputCommitments.Where(c => c.Id == commitmentId).Select(c => c.CommittedQuantity).SingleAsync(), Is.EqualTo(20m));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == allocation.Id), Is.EqualTo(1));
        Assert.That(await db.Notifications.CountAsync(n => n.UserId == s.Owner && n.EventType == "AllocationOffered" && n.ReferenceRecordId == allocation.Id), Is.EqualTo(1));
    }

    // UC-027 Step 5, UC-030 Step 6: nobody can answer for a deactivated owner, so the orchard gets nothing new but can still be lowered.
    [Test]
    public async Task InactiveOwner_GetsNothingNew_ButCanBeLowered()
    {
        var s = await SeedAsync("OFFER-INACTIVE");
        await CommitAsync(s, 30m);
        await CloseAndAllocateAsync(s, 20m);
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.Where(u => u.Id == s.Owner)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false));
        }
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/allocations/preview",
            new { pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, 21m) } }), HttpStatusCode.Conflict, "MemberOrchard.NotAvailableForSupply");
        await AssertErrorAsync(await AskAsync(s, await ContractItemIdAsync(s), 1m), HttpStatusCode.Conflict, "MemberOrchard.NotAvailableForSupply");
        await AllocateAsync(s, 5m);
        using var check = _factory.Services.CreateScope();
        Assert.That(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractAllocations.Where(a => a.SupplyRequestItemId == s.SupplyItemId)
            .Select(a => a.AllocatedQuantity).SingleAsync(), Is.EqualTo(5m));
    }

    // UC-027 Step 6.1, GBR-146: the cooperative pays for what it allocates, so more than the buyer takes needs its own confirmation.
    [Test]
    public async Task Allocation_AboveTheContract_NeedsConfirmation()
    {
        var s = await SeedAsync("OFFER-TARGET");
        await CommitAsync(s, 150m);
        await CloseAndAllocateAsync(s, 100m);
        var pairs = new[] { new AllocationPair(s.SupplyItemId, s.OrchardId, 150m) };
        var path = $"/api/output-contracts/{s.ContractId}/allocations";
        var preview = await (await _client.PostAsJsonAsync(path + "/preview", new { pairs })).Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(preview!.Warnings.Select(w => w.Code), Is.EqualTo(["ContractAllocation.AboveTarget"]));
        await AssertErrorAsync(await _client.PutAsJsonAsync(path, new { pairs, preview.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true }),
            HttpStatusCode.Conflict, "ContractAllocation.ConfirmationRequired");
        var applied = await _client.PutAsJsonAsync(path,
            new { pairs, preview.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true, confirmAboveTarget = true });
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await applied.Content.ReadAsStringAsync());
    }

    // UC-094 Steps 2.1 and 4.1: one open request at a time; a rejection changes neither the commitment nor the allocation.
    [Test]
    public async Task Adjustment_SecondRequestIsRefused_AndARejectionChangesNothing()
    {
        var s = await SeedAsync("OFFER-REJECT");
        var commitmentId = await CommitAsync(s, 20m);
        await CloseAndAllocateAsync(s, 20m);
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);
        UseToken(s.OwnerToken);
        var path = $"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}/adjustment-requests";
        var first = await _client.PostAsJsonAsync(path, new { requestedQuantity = 12m, reason = "Storm", rowVersion = await CommitmentRowVersionAsync(commitmentId) });
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), await first.Content.ReadAsStringAsync());
        await AssertErrorAsync(await _client.PostAsJsonAsync(path, new { requestedQuantity = 10m, reason = "Storm", rowVersion = await CommitmentRowVersionAsync(commitmentId) }),
            HttpStatusCode.Conflict, "CommitmentAdjustment.PendingExists");

        UseToken(s.RepresentativeToken);
        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/adjustment-requests"));
        var pending = list.RootElement.EnumerateArray().Single();
        var decision = $"/api/commitment-adjustments/{pending.GetProperty("id").GetGuid()}/decision";
        var version = pending.GetProperty("rowVersion").GetString();
        await AssertErrorAsync(await _client.PostAsJsonAsync(decision, new { decision = "Reject", rowVersion = version }), HttpStatusCode.BadRequest, "CommitmentAdjustment.TextRequired");
        var rejected = await _client.PostAsJsonAsync(decision, new { decision = "Reject", note = "The buyer needs the full quantity", rowVersion = version });
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await rejected.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var commitment = await db.OutputCommitments.AsNoTracking().SingleAsync(c => c.Id == commitmentId);
        var allocation = await db.ContractAllocations.AsNoTracking().SingleAsync(a => a.SupplyRequestItemId == s.SupplyItemId);
        Assert.That((commitment.CommittedQuantity, allocation.AllocatedQuantity, allocation.AcceptedQuantity), Is.EqualTo((20m, 20m, 20m)));
        Assert.That(await OwnerNoticesAsync(s, "CommitmentAdjustmentRejected"), Is.EqualTo(["Your commitment adjustment request has been rejected."]));
    }

    // GBR-31, GBR-143: the reservation of a supplementary request follows its lots; what was rejected can be asked again, not delivered again.
    [Test]
    public async Task SupplementaryQuota_FollowsDeliveriesInspectionsAndTheDeadline()
    {
        var s = await SeedAsync("OFFER-QUOTA");
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, s.SeasonId, s.Owner, s.RepresentativeId, HarvestRecordTestData.VietnamToday().AddDays(-1), 500m);
        await CommitAsync(s, 60m);
        await CloseAndAllocateAsync(s, 60m);
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);
        await InspectAsync(s, await SupplementaryLotAsync(s, harvestId, 60m, null), 60m, 0m);

        var itemId = await ContractItemIdAsync(s);
        var first = await AskAsync(s, itemId, 40m);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created), await first.Content.ReadAsStringAsync());
        await OfferTestData.AcceptPendingSupplementaryAsync(_factory.Services, s.OrchardId);
        var firstId = await NewestSupplementaryIdAsync(itemId);
        var lot = await SupplementaryLotAsync(s, harvestId, 40m, firstId);
        await AssertErrorAsync(await AskAsync(s, itemId, 1m), HttpStatusCode.BadRequest, "SupplementaryRequest.QuantityExceedsRemaining");

        await InspectAsync(s, lot, 30m, 10m);
        var second = await AskAsync(s, itemId, 10m);
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Created), await second.Content.ReadAsStringAsync());
        UseToken(s.OwnerToken);
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", SupplementaryLotBody(s, harvestId, 1m, firstId)),
            HttpStatusCode.BadRequest, "DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota");

        // The second request expires with 4 of 10 delivered and still waiting: only these 4 stay reserved.
        await OfferTestData.AcceptPendingSupplementaryAsync(_factory.Services, s.OrchardId);
        var secondId = await NewestSupplementaryIdAsync(itemId);
        await SupplementaryLotAsync(s, harvestId, 4m, secondId);
        using (var scope = _factory.Services.CreateScope())
        {
            var yesterday = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System).AddDays(-1);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SupplementaryRequests.Where(r => r.Id == secondId)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.DeliveryDeadline, yesterday).SetProperty(r => r.RequestDate, yesterday));
        }
        UseToken(s.OwnerToken);
        await AssertErrorAsync(await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", SupplementaryLotBody(s, harvestId, 1m, secondId)),
            HttpStatusCode.BadRequest, "DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota");
        await AssertErrorAsync(await AskAsync(s, itemId, 7m), HttpStatusCode.BadRequest, "SupplementaryRequest.QuantityExceedsRemaining");
        var third = await AskAsync(s, itemId, 6m);
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.Created), await third.Content.ReadAsStringAsync());
    }

    // JOB-06 Steps 1 to 3 and 6 (GBR-144, MSG-115 to MSG-117): each reminder once per user and milestone.
    [Test]
    public async Task Job06_RemindsOfCommitmentDeliveryAndOverdueItems_OnceEach()
    {
        var s = await SeedAsync("OFFER-DUE");
        var today = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        async Task RunAsync(DateOnly day)
        {
            using var scope = _factory.Services.CreateScope();
            await new HQSCare.Infrastructure.BackgroundJobs.SupplyDeadlineReminderCycleExecutor(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>())
                .RunAsync(day, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        async Task<Guid[]> RemindersAsync(string eventType, Guid recordId)
        {
            using var scope = _factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.AsNoTracking()
                .Where(n => n.UserId == s.Owner && n.EventType == eventType && n.ReferenceRecordId == recordId).Select(n => n.Id).ToArrayAsync();
        }

        // The response deadline of the seeded item is today, so yesterday is the day before it.
        await RunAsync(today.AddDays(-1));
        await RunAsync(today.AddDays(-1));
        Assert.That(await RemindersAsync("CommitmentDeadlineReminder", s.SupplyItemId), Has.Length.EqualTo(1));

        await CommitAsync(s, 10m);
        await CloseAndAllocateAsync(s, 10m);
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, s.OrchardId);
        var allocationId = (await ContractAllocationsAsync(s)).Single().GetProperty("id").GetGuid();
        // Its delivery deadline is in ten days.
        await RunAsync(today.AddDays(7));
        Assert.That(await RemindersAsync("DeliveryDeadlineReminder", allocationId), Is.Empty);
        await RunAsync(today.AddDays(8));
        await RunAsync(today.AddDays(8));
        Assert.That(await RemindersAsync("DeliveryDeadlineReminder", allocationId), Has.Length.EqualTo(1));
        // The cooperative moves the delivery deadline one day earlier: the orchard is reminded of the new day as well.
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SupplyRequestItems.Where(i => i.Id == s.SupplyItemId)
                .ExecuteUpdateAsync(u => u.SetProperty(i => i.DeliveryDeadline, today.AddDays(9)));
        }
        await RunAsync(today.AddDays(7));
        await RunAsync(today.AddDays(7));
        Assert.That(await RemindersAsync("DeliveryDeadlineReminder", allocationId), Has.Length.EqualTo(2));

        await RunAsync(today.AddDays(11));
        await RunAsync(today.AddDays(12));
        var itemId = await ContractItemIdAsync(s);
        using var verify = _factory.Services.CreateScope();
        var overdue = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.AsNoTracking()
            .Where(n => n.EventType == "ContractItemDeliveryOverdue" && n.ReferenceRecordId == itemId).Select(n => n.UserId).ToListAsync();
        Assert.That(overdue, Is.Unique.And.Contains(s.RepresentativeId).And.Not.Contains(s.Owner));
    }

    private async Task<HttpResponseMessage> AskAsync(Scenario s, Guid itemId, decimal quantity)
    {
        UseToken(s.RepresentativeToken);
        return await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/items/{itemId}/supplementary-requests", new
        {
            recipients = new[] { new { memberOrchardId = s.OrchardId, additionalQuantity = quantity } },
            deliveryDeadline = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System).AddDays(3), responseInformation = "Cooperative warehouse"
        });
    }

    private async Task<Guid> NewestSupplementaryIdAsync(Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SupplementaryRequests.AsNoTracking()
            .Where(r => r.ContractItemId == itemId).OrderByDescending(r => r.CreatedAt).Select(r => r.Id).FirstAsync();
    }

    private static object SupplementaryLotBody(Scenario s, Guid harvestId, decimal quantity, Guid? supplementaryRequestId) => new
    {
        lotCode = $"LOT-{Guid.NewGuid():N}", supplyRequestItemId = s.SupplyItemId, cropSeasonId = s.SeasonId, zoneId = s.ZoneId,
        deliveryDate = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
        deliveredQuantity = quantity, deliveryInformation = "Collection point", harvestRecordId = harvestId, supplementaryRequestId
    };

    private async Task<Guid> SupplementaryLotAsync(Scenario s, Guid harvestId, decimal quantity, Guid? supplementaryRequestId)
    {
        UseToken(s.OwnerToken);
        var created = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", SupplementaryLotBody(s, harvestId, quantity, supplementaryRequestId));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task InspectAsync(Scenario s, Guid lotId, decimal accepted, decimal rejected)
    {
        UseToken(s.RepresentativeToken);
        var received = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion = await LotRowVersionAsync(lotId), receivedQuantity = accepted + rejected });
        Assert.That(received.StatusCode, Is.EqualTo(HttpStatusCode.OK), await received.Content.ReadAsStringAsync());
        var inspected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", new
        {
            rowVersion = await LotRowVersionAsync(lotId), acceptedQuantity = accepted, rejectedQuantity = rejected, qualityResult = "Checked",
            rejectionReason = rejected > 0m ? "Bruised" : null, returnedQuantity = rejected > 0m ? rejected : (decimal?)null
        });
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspected.Content.ReadAsStringAsync());
    }

    private async Task<JsonElement[]> ContractAllocationsAsync(Scenario s)
    {
        UseToken(s.RepresentativeToken);
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/allocations"));
        return json.RootElement.EnumerateArray().Select(row => row.Clone()).ToArray();
    }

    private async Task<Guid> ContractItemIdAsync(Scenario s)
    {
        using var scope = _factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractItems.AsNoTracking().SingleAsync(i => i.OutputContractId == s.ContractId)).Id;
    }

    private async Task<string[]> OwnerNoticesAsync(Scenario s, string eventType)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.AsNoTracking()
            .Where(n => n.UserId == s.Owner && n.EventType == eventType).Select(n => n.Content).ToArrayAsync();
    }

    private async Task<(Guid Id, string Version, string Status, string Response)> SupplementaryAsync(Scenario s)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync("/api/supplementary-requests"));
        var row = json.RootElement.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("outputContractId").GetGuid() == s.ContractId);
        return (row.GetProperty("id").GetGuid(), row.GetProperty("rowVersion").GetString()!, row.GetProperty("status").GetString()!, row.GetProperty("responseStatus").GetString()!);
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

    private async Task<Scenario> SeedAsync(string prefix, decimal? price = null)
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
        var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10), price).Value;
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
        await AllocateAsync(s, quantity);
    }

    private async Task AllocateAsync(Scenario s, decimal quantity)
    {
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

    private async Task<JsonElement> SingleAllocationAsync(Guid orchardId)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{orchardId}/allocations"));
        return json.RootElement.EnumerateArray().Single().Clone();
    }

    private async Task<Guid> CreateLotAsync(Scenario s, Guid harvestId, decimal quantity, bool cancelled = false)
    {
        var created = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", LotBody(s, harvestId, quantity));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("id").GetGuid();
        if (cancelled)
        {
            var cancel = await _client.PostAsJsonAsync($"/api/delivery-lots/{id}/cancel", new { rowVersion = await LotRowVersionAsync(id), reason = "Truck broke down" });
            Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancel.Content.ReadAsStringAsync());
        }
        return id;
    }

    private async Task<byte[]> LotRowVersionAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == id)).RowVersion;
    }

    private async Task<byte[]> ContractRowVersionAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.OutputContracts.AsNoTracking().SingleAsync(c => c.Id == id)).RowVersion;
    }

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
