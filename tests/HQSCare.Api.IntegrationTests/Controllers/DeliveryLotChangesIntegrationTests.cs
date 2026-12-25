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

namespace HQSCare.Api.IntegrationTests.Controllers;

// FE-02 AMENDMENT-v0.5 Â§3: lot edit/cancel (GBR-125), allocation confirmation (GBR-128), trip reference (GBR-129).
[TestFixture]
[NonParallelizable]
public class DeliveryLotChangesIntegrationTests
{
    private static readonly string[] _expectedGradeNames = ["Loáº¡i 1", "Loáº¡i 2"];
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

    private sealed record Seed(string OwnerToken, Guid OrchardId, Guid ZoneId, Guid SeasonId, Guid SupplyId, Guid ContractId, Guid ItemId, Guid HarvestId,
        Guid VarietyId = default);

    private async Task<Seed> SeedAsync(decimal allocated = 10m, decimal? downgradedPrice = null)
    {
        var (token, _, _, _, actor) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        Guid orchardId, zoneId, seasonId, supplyId, contractId, itemId, varietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actor, "LOTCHG");
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
            var suffix = Guid.NewGuid().ToString("N");
            var contract = OutputContract.Create($"LC-{suffix}", "Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id, "Loại 1").Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"LR-{suffix}").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10), 5000m, downgradedPrice).Value;
            request.Publish(day);
            var allocation = ContractAllocation.Create(orchard.Id, supply.Id, allocated, day).Value;
            await db.AddRangeAsync(contract, request, allocation);
            await db.SaveChangesAsync();
            orchardId = orchard.Id; zoneId = zone.Id; seasonId = season.Id; supplyId = supply.Id; contractId = contract.Id; itemId = item.Id;
            varietyId = variety.Id;
        }
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, seasonId, actor, repId, harvestDate);
        return new Seed(token, orchardId, zoneId, seasonId, supplyId, contractId, itemId, harvestId, varietyId);
    }

    private void As(string token) => _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private Task<HttpResponseMessage> CreateLotAsync(Seed s, decimal quantity, bool confirm = false, string? trip = null,
        DateOnly? deliveryDate = null, string? lotCode = null, Guid? supplementaryRequestId = null) =>
        _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/delivery-lots", new
        {
            lotCode = lotCode ?? $"LOT-{Guid.NewGuid():N}",
            supplyRequestItemId = s.SupplyId,
            cropSeasonId = s.SeasonId,
            zoneId = s.ZoneId,
            harvestRecordId = s.HarvestId,
            supplementaryRequestId,
            deliveryDate = deliveryDate ?? HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
            deliveredQuantity = quantity,
            deliveryInformation = "Collection point",
            deliveryTripReference = trip,
            confirmAboveAllocation = confirm
        });

    private static async Task<(Guid Id, string RowVersion)> ReadLotAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.GetProperty("rowVersion").GetString()!);
    }

    // AMENDMENT-v0.7 Â§A2: a lot is weighed (Received) before inspection.
    private async Task<string> ReceiveAsync(Guid lotId, string rowVersion, decimal quantity)
    {
        var received = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion, receivedQuantity = quantity });
        Assert.That(received.StatusCode, Is.EqualTo(HttpStatusCode.OK), await received.Content.ReadAsStringAsync());
        return (await ReadLotAsync(received)).RowVersion;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(text, Does.Contain(code));
    }

    private Task<HttpResponseMessage> UpdateAsync(Guid id, string rowVersion, decimal quantity, string? reason = "Scale error",
        bool confirm = false, string information = "Collection point", string? trip = "TRIP-1", DateOnly? deliveryDate = null) =>
        _client.PutAsJsonAsync($"/api/delivery-lots/{id}", new
        {
            rowVersion,
            reason,
            deliveryDate = deliveryDate ?? HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System),
            deliveredQuantity = quantity,
            deliveryInformation = information,
            deliveryTripReference = trip,
            confirmAboveAllocation = confirm
        });

    [Test]
    public async Task Rf26_CreateLot_WithDeliveryBeforeAttachedHarvest_LeavesNoLot()
    {
        var seeded = await SeedAsync();
        As(seeded.OwnerToken);
        var deliveryDate = HarvestRecordTestData.VietnamToday().AddDays(-2);
        var lotCode = $"LOT-{Guid.NewGuid():N}";
        using var rejected = await CreateLotAsync(seeded, 6m, deliveryDate: deliveryDate, lotCode: lotCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var created = await db.DeliveryLots.AsNoTracking().AnyAsync(lot => lot.LotCode == lotCode);
        Assert.That(created, Is.False, "The rejected date must not persist a delivery lot.");
        await AssertProblemAsync(rejected, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
    }

    [Test]
    public async Task Rf26_UpdateLot_WithDeliveryBeforeAttachedHarvest_LeavesStateAndVersionUntouched()
    {
        var seeded = await SeedAsync();
        As(seeded.OwnerToken);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        using var created = await CreateLotAsync(seeded, 6m, trip: "TRIP-1", deliveryDate: harvestDate);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var (id, rowVersion) = await ReadLotAsync(created);
        using var rejected = await UpdateAsync(id, rowVersion, 6m, deliveryDate: harvestDate.AddDays(-1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.DeliveryLots.AsNoTracking().SingleAsync(lot => lot.Id == id);
        var audit = await db.ChangeHistories.AsNoTracking().AnyAsync(history => history.EntityId == id && history.Action == "Update");
        var notified = await db.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={id} AND EventKind='DeliveryChanged'").SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.DeliveryDate, Is.EqualTo(harvestDate));
            Assert.That(stored.DeliveredQuantity, Is.EqualTo(6m));
            Assert.That(stored.RowVersion, Is.EqualTo(Convert.FromBase64String(rowVersion)));
            Assert.That(audit, Is.False);
            Assert.That(notified, Is.Zero);
        });
        await AssertProblemAsync(rejected, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Rf27_UpdateLot_WithNoHarvestProof_OnlyRechecksWhenIncreasing(bool increases)
    {
        var seeded = await SeedAsync();
        As(seeded.OwnerToken);
        using var created = await CreateLotAsync(seeded, 6m, trip: "TRIP-1");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var (id, _) = await ReadLotAsync(created);
        byte[] token;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lot = await db.DeliveryLots.SingleAsync(item => item.Id == id);
            // Simulate a historical unattached lot with no verified substitute on the integration database.
            db.Entry(lot).Property(item => item.HarvestRecordId).CurrentValue = null;
            await db.SaveChangesAsync();
            token = lot.RowVersion;
        }

        using var result = await UpdateAsync(id, Convert.ToBase64String(token), increases ? 7m : 5m);
        using var verifyScope = _factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await verifiedDb.DeliveryLots.AsNoTracking().SingleAsync(item => item.Id == id);
        var updates = await verifiedDb.ChangeHistories.AsNoTracking()
            .CountAsync(history => history.EntityId == id && history.Action == "Update");
        var events = await verifiedDb.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={id} AND EventKind='DeliveryChanged'").SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.DeliveredQuantity, Is.EqualTo(increases ? 6m : 5m));
            Assert.That(stored.RowVersion.SequenceEqual(token), Is.EqualTo(increases));
            Assert.That(updates, Is.EqualTo(increases ? 0 : 1));
            Assert.That(events, Is.EqualTo(increases ? 0 : 1));
        });
        if (increases)
        {
            await AssertProblemAsync(result, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
        }
        else
        {
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [TestCase(-1, true)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    [TestCase(-1, false)]
    public async Task Rf27_UpdateSupplementaryLot_AppliesDeadlineOnlyToIncrease(int daysFromDeadline, bool increases)
    {
        var seeded = await SeedAsync();
        As(seeded.OwnerToken);
        var today = HarvestRecordTestData.VietnamToday();
        var request = SupplementaryRequest.Create(seeded.ItemId, seeded.OrchardId, 10m,
            today.AddDays(-2), today, 0m, 100m, "Supplementary collection").Value;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.SupplementaryRequests.Add(request);
            await db.SaveChangesAsync();
        }

        using var created = await CreateLotAsync(seeded, 6m, trip: "TRIP-1", supplementaryRequestId: request.Id);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        var (id, token) = await ReadLotAsync(created);
        if (daysFromDeadline != 0)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var storedRequest = await db.SupplementaryRequests.SingleAsync(item => item.Id == request.Id);
            db.Entry(storedRequest).Property(item => item.DeliveryDeadline).CurrentValue = today.AddDays(daysFromDeadline);
            await db.SaveChangesAsync();
        }

        var proposed = increases ? 7m : 5m;
        using var result = await UpdateAsync(id, token, proposed);
        var rejected = daysFromDeadline < 0 && increases;
        if (rejected)
        {
            await AssertProblemAsync(result, HttpStatusCode.BadRequest, "DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota");
        }
        else
        {
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), await result.Content.ReadAsStringAsync());
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await verifiedDb.DeliveryLots.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(stored.SupplementaryRequestId, Is.EqualTo(request.Id));
            Assert.That(stored.DeliveredQuantity, Is.EqualTo(rejected ? 6m : proposed));
            Assert.That(stored.RowVersion.SequenceEqual(Convert.FromBase64String(token)), Is.EqualTo(rejected));
        });
    }

    [Test]
    public async Task AboveAllocation_RequiresConfirmation_AndTripReferenceRoundTrips()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);

        await AssertProblemAsync(await CreateLotAsync(s, 12m), HttpStatusCode.BadRequest, "DeliveryLot.AllocationExceededConfirmationRequired");
        var created = await CreateLotAsync(s, 12m, confirm: true, trip: "  TRIP-1  ");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        var (lotId, _) = await ReadLotAsync(created);

        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots/{lotId}"));
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("deliveryTripReference").GetString(), Is.EqualTo("TRIP-1"));
            Assert.That(detail.RootElement.GetProperty("cancellationReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
        // Allocation is 10 and 12 are already delivered: even 1 more needs confirmation.
        await AssertProblemAsync(await CreateLotAsync(s, 1m), HttpStatusCode.BadRequest, "DeliveryLot.AllocationExceededConfirmationRequired");
    }

    [Test]
    public async Task Update_OwnerEditsPendingLot_WritesHistoryAndNotifiesRepresentatives()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 6m, trip: "TRIP-1"));

        await AssertProblemAsync(await UpdateAsync(lotId, rowVersion, 6m, reason: "  "), HttpStatusCode.BadRequest, "DeliveryLot.Reason.Required");
        await AssertProblemAsync(await UpdateAsync(lotId, rowVersion, 6m), HttpStatusCode.BadRequest, "DeliveryLot.NoChanges");
        await AssertProblemAsync(await UpdateAsync(lotId, rowVersion, 11m), HttpStatusCode.BadRequest, "DeliveryLot.AllocationExceededConfirmationRequired");

        var updated = await UpdateAsync(lotId, rowVersion, 8m, information: "Warehouse B");
        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.OK), await updated.Content.ReadAsStringAsync());
        await AssertProblemAsync(await UpdateAsync(lotId, rowVersion, 9m), HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        As(foreignToken);
        await AssertProblemAsync(await UpdateAsync(lotId, (await ReadLotAsync(updated)).RowVersion, 9m), HttpStatusCode.NotFound, "DeliveryLot.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == lotId && h.Action == "Update");
        var detail = await db.Database.SqlQuery<string>(
            $"SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE TargetId={lotId} AND EventKind='DeliveryChanged'").SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(lot.DeliveredQuantity, Is.EqualTo(8m));
            Assert.That(lot.DeliveryInformation, Is.EqualTo("Warehouse B"));
            Assert.That(history.ChangedFields, Is.EqualTo("DeliveredQuantity,DeliveryInformation"));
            Assert.That(history.Reason, Is.EqualTo("Scale error"));
            Assert.That(detail, Does.Contain(lot.LotCode).And.Contain("Scale error"));
        });
    }

    [Test]
    public async Task Cancel_ReleasesAllocationAndTotals_AndAllowsContractCancellation()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 10m));

        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/cancel", new { rowVersion, reason = "" }),
            HttpStatusCode.BadRequest, "DeliveryLot.Reason.Required");
        var cancelled = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/cancel", new { rowVersion, reason = "  Wrong orchard zone  " });
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancelled.Content.ReadAsStringAsync());
        var (_, cancelledVersion) = await ReadLotAsync(cancelled);
        await AssertProblemAsync(await UpdateAsync(lotId, cancelledVersion, 5m), HttpStatusCode.Conflict, "DeliveryLot.NotEditable");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/cancel", new { rowVersion = cancelledVersion, reason = "Again" }),
            HttpStatusCode.Conflict, "DeliveryLot.NotEditable");

        // The cancelled lot no longer counts toward the allocation.
        var replacement = await CreateLotAsync(s, 10m);
        Assert.That(replacement.StatusCode, Is.EqualTo(HttpStatusCode.Created), await replacement.Content.ReadAsStringAsync());
        var (replacementId, replacementVersion) = await ReadLotAsync(replacement);

        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        using (var summary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/fulfillment/summary?itemId={s.ItemId}")))
        {
            Assert.That(summary.RootElement.GetProperty("items")[0].GetProperty("totalDelivered").GetDecimal(), Is.EqualTo(10m));
        }
        using (var cancelledPage = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots?orchardId={s.OrchardId}&status=Cancelled")))
        {
            var row = cancelledPage.RootElement.GetProperty("items")[0];
            Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("Cancelled"));
            Assert.That(row.GetProperty("cancellationReason").GetString(), Is.EqualTo("Wrong orchard zone"));
        }

        As(s.OwnerToken);
        var second = await _client.PostAsJsonAsync($"/api/delivery-lots/{replacementId}/cancel", new { rowVersion = replacementVersion, reason = "Duplicate" });
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        As(htxToken);
        byte[] contractVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            contractVersion = (await db.OutputContracts.AsNoTracking().SingleAsync(c => c.Id == s.ContractId)).RowVersion;
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == lotId && h.Action == "StatusChange" && h.Reason == "Wrong orchard zone"), Is.EqualTo(1));
            Assert.That(await db.Database.SqlQuery<int>(
                $"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={lotId} AND EventKind='DeliveryChanged'").SingleAsync(), Is.EqualTo(1));
        }
        var contractCancel = await _client.PostAsJsonAsync($"/api/output-contracts/{s.ContractId}/cancel",
            new { rowVersion = Convert.ToBase64String(contractVersion), reason = "Buyer withdrew" });
        Assert.That(contractCancel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await contractCancel.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task InspectedLot_CannotBeEditedOrCancelled_AndRepresentativeCannotEdit()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 5m));

        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        Assert.That((await UpdateAsync(lotId, rowVersion, 4m)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var receivedVersion = await ReceiveAsync(lotId, rowVersion, 5m);
        var inspected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect",
            new { rowVersion = receivedVersion, acceptedQuantity = 5m, rejectedQuantity = 0m, qualityResult = "Good" });
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await inspected.Content.ReadAsStringAsync());
        var inspectedVersion = json.RootElement.GetProperty("rowVersion").GetString()!;

        As(s.OwnerToken);
        await AssertProblemAsync(await UpdateAsync(lotId, inspectedVersion, 4m), HttpStatusCode.Conflict, "DeliveryLot.NotEditable");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/cancel", new { rowVersion = inspectedVersion, reason = "Late" }),
            HttpStatusCode.Conflict, "DeliveryLot.NotEditable");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That((await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId)).Status, Is.EqualTo(DeliveryLotStatus.Inspected));
    }

    [Test]
    public async Task CorrectInspection_UpdatesResultHistoryAndNotifiesOwner()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 10m));
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        var body = new { rowVersion, reason = "Recount", acceptedQuantity = 7m, rejectedQuantity = 3m, qualityResult = "Good", rejectionReason = "Bruised",
            returnedQuantity = (decimal?)3m };
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body),
            HttpStatusCode.Conflict, "DeliveryLot.NotInspected");
        var receivedVersion = await ReceiveAsync(lotId, rowVersion, 10m);
        var inspected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect",
            new { rowVersion = receivedVersion, acceptedQuantity = 10m, rejectedQuantity = 0m, qualityResult = "Good" });
        var (_, inspectedVersion) = await ReadLotAsync(inspected);

        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body with { rowVersion = inspectedVersion, reason = " " }),
            HttpStatusCode.BadRequest, "DeliveryLot.Reason.Required");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections",
                body with { rowVersion = inspectedVersion, acceptedQuantity = 10m, rejectedQuantity = 0m, rejectionReason = (string?)null!, returnedQuantity = (decimal?)null }),
            HttpStatusCode.BadRequest, "DeliveryLot.NoChanges");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body with { rowVersion = inspectedVersion, acceptedQuantity = 6m }),
            HttpStatusCode.BadRequest, "DeliveryLot.MassConservationViolation");
        var corrected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body with { rowVersion = inspectedVersion });
        Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await corrected.Content.ReadAsStringAsync());
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body with { rowVersion = inspectedVersion }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using (var summary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/fulfillment/summary?itemId={s.ItemId}")))
        {
            Assert.That(summary.RootElement.GetProperty("items")[0].GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(7m));
        }
        As(s.OwnerToken);
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspection-corrections", body)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == lotId && h.Action == "Update").ToListAsync();
        var correction = history.Single(h => h.Reason == "Recount");
        var notified = await db.Notifications.CountAsync(n => n.ReferenceRecordId == lotId && n.EventType == "DeliveryInspectionCorrected");
        Assert.Multiple(() =>
        {
            Assert.That(correction.ChangedFields, Is.EqualTo("AcceptedQuantity,RejectedQuantity,RejectionReason,RejectionDisposition"));
            Assert.That(correction.OldValues, Does.Contain("\"AcceptedQuantity\":10"));
            Assert.That(notified, Is.EqualTo(1));
        });
    }

    // FE-02 AMENDMENT-v0.5 Â§5: allocation floor (MSG-86) and commitment change notice (MSG-84).
    [Test]
    public async Task Allocation_BelowDelivered_IsRejected_AndCommitmentChangeNotifiesCooperative()
    {
        var s = await SeedAsync(10m);
        As(s.OwnerToken);
        var submitted = await _client.PostAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = s.SupplyId, quantity = 10m, notes = "Initial" } } });
        Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.OK).Or.EqualTo(HttpStatusCode.Created), await submitted.Content.ReadAsStringAsync());
        Guid commitmentId;
        string commitmentVersion;
        using (var json = JsonDocument.Parse(await submitted.Content.ReadAsStringAsync()))
        {
            var first = json.RootElement.GetProperty("items")[0];
            commitmentId = first.GetProperty("id").GetGuid();
            commitmentVersion = first.GetProperty("rowVersion").GetString()!;
        }
        Assert.That((await CreateLotAsync(s, 8m)).StatusCode, Is.EqualTo(HttpStatusCode.OK).Or.EqualTo(HttpStatusCode.Created));
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        var previewPath = $"/api/output-contracts/{s.ContractId}/allocations/preview";
        var below = await _client.PostAsJsonAsync(previewPath, new { pairs = new[] { new { supplyRequestItemId = s.SupplyId, memberOrchardId = s.OrchardId, quantity = 7m } } });
        await AssertProblemAsync(below, HttpStatusCode.BadRequest, "ContractAllocation.BelowDeliveredQuantity");
        var atDelivered = await _client.PostAsJsonAsync(previewPath, new { pairs = new[] { new { supplyRequestItemId = s.SupplyId, memberOrchardId = s.OrchardId, quantity = 8m } } });
        Assert.That(atDelivered.StatusCode, Is.EqualTo(HttpStatusCode.OK), await atDelivered.Content.ReadAsStringAsync());

        As(s.OwnerToken);
        var revised = await _client.PutAsJsonAsync($"/api/orchards/{s.OrchardId}/output-commitments/{commitmentId}",
            new { quantity = 6m, notes = "Initial", reason = "Crop loss", rowVersion = commitmentVersion });
        Assert.That(revised.StatusCode, Is.EqualTo(HttpStatusCode.OK), await revised.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var detail = await db.Database.SqlQuery<string>(
            $"SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE TargetId={commitmentId} AND EventKind='CommitmentChanged'").SingleAsync();
        Assert.That(detail, Does.Contain("from 10 to 6").And.Contain("allocation of 10").And.Contain("Reason: Crop loss"));
        Assert.That(await db.ContractAllocations.Where(a => a.MemberOrchardId == s.OrchardId && a.SupplyRequestItemId == s.SupplyId)
            .Select(a => a.AllocatedQuantity).SingleAsync(), Is.EqualTo(10m), "A commitment change must not alter the allocation.");
    }

    // AMENDMENT-v0.7 Â§A2 (UC-091, GBR-136/137): weighing, correction before inspection and the owner's response.
    [Test]
    public async Task Receipt_WeighsCorrectsAndOwnerResponds_BeforeInspection()
    {
        var s = await SeedAsync();
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 10m));
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion, receivedQuantity = 10m })).StatusCode,
            Is.EqualTo(HttpStatusCode.Forbidden));

        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion, receivedQuantity = 9m }),
            HttpStatusCode.BadRequest, "DeliveryLot.WeighingNoteRequired");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion, receivedQuantity = 0m }),
            HttpStatusCode.BadRequest, "DeliveryLot.ReceivedQuantityInvalid");
        var received = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion, receivedQuantity = 9.5m });
        Assert.That(received.StatusCode, Is.EqualTo(HttpStatusCode.OK), await received.Content.ReadAsStringAsync());
        var (_, receivedVersion) = await ReadLotAsync(received);
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion = receivedVersion, receivedQuantity = 9.5m }),
            HttpStatusCode.Conflict, "DeliveryLot.NotDelivered");

        As(s.OwnerToken);
        await AssertProblemAsync(await UpdateAsync(lotId, receivedVersion, 8m), HttpStatusCode.Conflict, "DeliveryLot.NotEditable");
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-response",
            new { rowVersion = receivedVersion, action = "Dispute", reason = " " }), HttpStatusCode.BadRequest, "DeliveryLot.ReceiptDisputeReasonRequired");
        var disputed = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-response",
            new { rowVersion = receivedVersion, action = "Dispute", reason = "Our scale showed 10 kg" });
        Assert.That(disputed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await disputed.Content.ReadAsStringAsync());
        var (_, disputedVersion) = await ReadLotAsync(disputed);

        As(htxToken);
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-corrections",
            new { rowVersion = disputedVersion, reason = " ", receivedQuantity = 10m }), HttpStatusCode.BadRequest, "DeliveryLot.Reason.Required");
        var corrected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-corrections",
            new { rowVersion = disputedVersion, reason = "Re-weighed", receivedQuantity = 10m });
        Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await corrected.Content.ReadAsStringAsync());
        var (_, correctedVersion) = await ReadLotAsync(corrected);

        using (var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots/{lotId}")))
        {
            var root = detail.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Received"));
                Assert.That(root.GetProperty("receivedQuantity").GetDecimal(), Is.EqualTo(10m));
                Assert.That(root.GetProperty("shrinkage").GetDecimal(), Is.Zero);
                Assert.That(root.GetProperty("receiptDisputeReason").ValueKind, Is.EqualTo(JsonValueKind.Null), "A corrected weighing clears the old dispute.");
            });
        }

        As(s.OwnerToken);
        var acknowledged = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-response",
            new { rowVersion = correctedVersion, action = "Acknowledge" });
        Assert.That(acknowledged.StatusCode, Is.EqualTo(HttpStatusCode.OK), await acknowledged.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        var receivedNotices = await db.Notifications.AsNoTracking()
            .Where(n => n.ReferenceRecordId == lotId && n.EventType == "DeliveryLotReceived").ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
            Assert.That(lot.ReceiptAcknowledgedAt, Is.Not.Null);
            Assert.That(receivedNotices, Has.Count.EqualTo(2), "MSG-104 is sent for the weighing and for its correction.");
            Assert.That(receivedNotices.Select(n => n.Content), Has.None.Contains("Re-weighed"), "GBR-135: cooperative text never enters notifications.");
        });
    }

    // AMENDMENT-v0.7 Â§A3 (GBR-139/140): the rejected quantity is split into downgraded, returned and destroyed parts.
    [Test]
    public async Task Inspect_RequiresDispositionOfRejectedQuantity()
    {
        var s = await SeedAsync(downgradedPrice: null);
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 10m));
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        var receivedVersion = await ReceiveAsync(lotId, rowVersion, 10m);
        var path = $"/api/delivery-lots/{lotId}/inspect";
        var body = new
        {
            rowVersion = receivedVersion, acceptedQuantity = 7m, rejectedQuantity = 3m, qualityResult = "Partial", rejectionReason = "Bruised",
            downgradedQuantity = (decimal?)null, returnedQuantity = (decimal?)null, destroyedQuantity = (decimal?)null, destructionReason = (string?)null
        };

        await AssertProblemAsync(await _client.PostAsJsonAsync(path, body), HttpStatusCode.BadRequest, "DeliveryLot.RejectionDispositionRequired");
        await AssertProblemAsync(await _client.PostAsJsonAsync(path, body with { returnedQuantity = (decimal?)1m }),
            HttpStatusCode.BadRequest, "DeliveryLot.RejectionDispositionRequired");
        await AssertProblemAsync(await _client.PostAsJsonAsync(path, body with { downgradedQuantity = (decimal?)1m, returnedQuantity = (decimal?)2m }),
            HttpStatusCode.BadRequest, "DeliveryLot.DowngradedPriceMissing");
        await AssertProblemAsync(await _client.PostAsJsonAsync(path, body with { returnedQuantity = (decimal?)2m, destroyedQuantity = (decimal?)1m }),
            HttpStatusCode.BadRequest, "DeliveryLot.DestructionReasonRequired");
        var inspected = await _client.PostAsJsonAsync(path,
            body with { returnedQuantity = (decimal?)2m, destroyedQuantity = (decimal?)1m, destructionReason = "Rotten" });
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspected.Content.ReadAsStringAsync());

        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots/{lotId}"));
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("returnedQuantity").GetDecimal(), Is.EqualTo(2m));
            Assert.That(detail.RootElement.GetProperty("destroyedQuantity").GetDecimal(), Is.EqualTo(1m));
            Assert.That(detail.RootElement.GetProperty("downgradedQuantity").GetDecimal(), Is.Zero);
            Assert.That(detail.RootElement.GetProperty("grade").GetString(), Is.EqualTo("Loại 1"), "F1 (a): the accepted part defaults to the contract grade.");
        });
        await AssertProblemAsync(await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt-corrections",
                new { rowVersion = detail.RootElement.GetProperty("rowVersion").GetString(), reason = "Late", receivedQuantity = 9m, weighingNote = "Scale" }),
            HttpStatusCode.Conflict, "DeliveryLot.NotReceived");
    }

    // AMENDMENT-v0.7 Â§A4 (GBR-140): with a substandard purchase price the cooperative may buy the rejected fruit.
    [Test]
    public async Task Inspect_DowngradedPart_IsAllowedWhenTheItemHasASubstandardPrice()
    {
        var s = await SeedAsync(downgradedPrice: 3000m);
        As(s.OwnerToken);
        var (lotId, rowVersion) = await ReadLotAsync(await CreateLotAsync(s, 10m));
        using (var request = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots/{lotId}")))
        {
            Assert.That(request.RootElement.GetProperty("status").GetString(), Is.EqualTo("Delivered"));
        }
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        var receivedVersion = await ReceiveAsync(lotId, rowVersion, 10m);
        var inspected = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", new
        {
            rowVersion = receivedVersion, acceptedQuantity = 6m, rejectedQuantity = 4m, qualityResult = "Small fruit", rejectionReason = "Under size",
            downgradedQuantity = 4m, returnedQuantity = 0m, destroyedQuantity = 0m
        });
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspected.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        var supply = await db.SupplyRequestItems.AsNoTracking().SingleAsync(i => i.Id == s.SupplyId);
        Assert.Multiple(() =>
        {
            Assert.That(lot.DowngradedQuantity, Is.EqualTo(4m));
            Assert.That(supply.DowngradedMemberPrice, Is.EqualTo(3000m));
        });
    }

    // AMENDMENT-v0.7 F1 (a): grade names are suggested per variety, for representatives only.
    [Test]
    public async Task GradeSuggestions_ListActiveNamesOfTheVariety()
    {
        var s = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.HarvestGrades.AddRangeAsync(HarvestGrade.Create(s.OrchardId, s.VarietyId, "Loáº¡i 2", 2).Value,
                HarvestGrade.Create(s.OrchardId, s.VarietyId, "Loáº¡i 1", 1).Value);
            await db.SaveChangesAsync();
        }
        As(s.OwnerToken);
        Assert.That((await _client.GetAsync($"/api/grade-suggestions?varietyId={s.VarietyId}")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        await AssertProblemAsync(await _client.GetAsync($"/api/grade-suggestions?varietyId={Guid.NewGuid()}"), HttpStatusCode.NotFound, "Variety.NotFound");
        var names = await _client.GetFromJsonAsync<string[]>($"/api/grade-suggestions?varietyId={s.VarietyId}");
        Assert.That(names, Is.EqualTo(_expectedGradeNames));
    }
}
