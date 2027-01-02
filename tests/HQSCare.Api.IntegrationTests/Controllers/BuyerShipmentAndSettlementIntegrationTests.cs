using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>AMENDMENT-v0.9 §2 to §5: shipments (UC-095), buyer returns (UC-096) and member settlement (UC-097 to UC-099) through the public API.</summary>
[TestFixture]
[NonParallelizable]
public sealed class BuyerShipmentAndSettlementIntegrationTests
{
    private MemoryStorage _storage = null!;
    private StorageFactory _factory = null!;
    private HttpClient _coop = null!;
    private HttpClient _ownerA = null!;
    private HttpClient _ownerB = null!;
    private Guid _coopId;
    private Guid _ownerAId;
    private Guid _ownerBId;

    [SetUp]
    public async Task SetUp()
    {
        _storage = new MemoryStorage();
        _factory = new StorageFactory(_storage);
        (_coop, _coopId) = await LoginAsync(Roles.CooperativeRepresentative);
        (_ownerA, _ownerAId) = await LoginAsync(Roles.OrchardOwner);
        (_ownerB, _ownerBId) = await LoginAsync(Roles.OrchardOwner);
    }

    [TearDown]
    public async Task TearDown()
    {
        _coop.Dispose();
        _ownerA.Dispose();
        _ownerB.Dispose();
        await _factory.DisposeAsync();
    }

    // Item 100 kg, tolerance 10%, member price 20 000, substandard price 5 000, service fee 500.
    // Orchard A: allocation 60, lot 60 accepted. Orchard B: allocation 40, lot 45 accepted and 4 bought as substandard.
    private sealed record Orchard(Guid Id, Guid LotId, string LotCode, Guid SeasonId, Guid HandoverLineId);

    private sealed record Seed(Guid ContractId, Guid ItemId, Guid RequestId, DateOnly Today, Orchard A, Orchard B)
    {
        public string Contract => $"/api/output-contracts/{ContractId}";
    }

    [Test]
    public async Task FullFlow_ShipReturnCompleteSettleAndPay()
    {
        var seed = await SeedAsync();

        // UC-095: the proposal takes the allocated produce only, although orchard B has 5 kg more.
        using (var proposal = await GetAsync(_coop, seed.Contract + "/shipment-proposal"))
        {
            var item = proposal.RootElement.GetProperty("items").EnumerateArray().Single();
            var lines = item.GetProperty("lines").EnumerateArray().ToDictionary(l => l.GetProperty("deliveryLotId").GetGuid(), l => l.GetProperty("proposedQuantity").GetDecimal());
            Assert.Multiple(() =>
            {
                Assert.That(item.GetProperty("remainingQuantity").GetDecimal(), Is.EqualTo(100m));
                Assert.That(lines, Is.EqualTo(new Dictionary<Guid, decimal> { [seed.A.LotId] = 60m, [seed.B.LotId] = 40m }));
            });
        }
        await AssertErrorAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60.0001m)]), HttpStatusCode.BadRequest, "BuyerShipment.ExceedsUnshipped");
        // The seeded lots reached the cooperative two days ago, so nothing can have left for the buyer before that.
        await AssertErrorAsync(await ShipAsync(seed with { Today = seed.Today.AddDays(-3) }, "GH-01", [(seed.A.LotId, 60m)]), HttpStatusCode.BadRequest, "BuyerShipment.DateInvalid");
        var document = await UploadAsync("BuyerShipment", seed.ContractId, "delivery note.pdf");
        await OkAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)], uploads: [document]));
        await AssertErrorAsync(await ShipAsync(seed, "gh-01", [(seed.B.LotId, 1m)]), HttpStatusCode.Conflict, "BuyerShipment.CodeAlreadyExists");

        using var shipments = await GetAsync(_coop, seed.Contract + "/shipments");
        var shipment = shipments.RootElement.EnumerateArray().Single();
        var shipmentId = shipment.GetProperty("id").GetGuid();
        var shipmentLines = shipment.GetProperty("lines").EnumerateArray().ToDictionary(l => l.GetProperty("deliveryLotId").GetGuid(), l => l.GetProperty("id").GetGuid());
        var attachmentId = shipment.GetProperty("documents").EnumerateArray().Single().GetProperty("attachmentId").GetGuid();
        Assert.That((await _coop.GetAsync($"{seed.Contract}/attachments/{attachmentId}/content")).StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // UC-096: 10 kg of orchard A come back; only owner A is told, without the buyer or the note.
        await AssertErrorAsync(await ReturnAsync(seed, shipmentId, shipmentLines[seed.A.LotId], 60.0001m), HttpStatusCode.BadRequest, "BuyerShipment.ReturnExceedsShipped");
        await OkAsync(await ReturnAsync(seed, shipmentId, shipmentLines[seed.A.LotId], 10m));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notice = await db.Notifications.AsNoTracking().SingleAsync(n => n.EventType == "BuyerReturnRecorded" && n.ReferenceRecordId == seed.A.LotId);
            Assert.Multiple(() =>
            {
                Assert.That(notice.UserId, Is.EqualTo(_ownerAId));
                Assert.That(notice.Content, Is.EqualTo($"Part of delivery lot {seed.A.LotCode} (10 KG) was returned. Reason: pesticide residue."));
            });
        }
        using (var progress = await GetAsync(_coop, seed.Contract + "/fulfillment/summary"))
        {
            var item = progress.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Multiple(() =>
            {
                Assert.That(item.GetProperty("totalShipped").GetDecimal(), Is.EqualTo(100m));
                Assert.That(item.GetProperty("totalReturned").GetDecimal(), Is.EqualTo(10m));
                Assert.That(item.GetProperty("totalReceived").GetDecimal(), Is.EqualTo(109m));
                Assert.That(item.GetProperty("totalShrinkage").GetDecimal(), Is.EqualTo(1m));
            });
        }

        // GBR-147: 90 kg are within the 10% tolerance. Settlement waits for the end of the contract.
        await AssertErrorAsync(await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null), HttpStatusCode.Conflict, "SettlementStatement.ContractNotEnded");
        await CompleteAsync(seed);

        // UC-097: drafts are only visible to the cooperative.
        Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var drafts = await StatementsAsync(seed);
        var a = drafts.Single(s => s.OrchardId == seed.A.Id);
        var b = drafts.Single(s => s.OrchardId == seed.B.Id);
        Assert.Multiple(() =>
        {
            // A: 50 sold x 20 000 = 1 000 000, minus 50 x 500 fee and 10 x 30 000 input advance.
            Assert.That((a.Status, a.Sale, a.Payable), Is.EqualTo(("Draft", 1_000_000m, 675_000m)));
            // B: 40 sold x 20 000 + 4 substandard x 5 000 = 820 000, minus 40 x 500; the 5 kg above the allocation are not paid.
            Assert.That((b.Status, b.Sale, b.Payable), Is.EqualTo(("Draft", 820_000m, 500_000m)));
            Assert.That(b.Lines.Select(l => (l.Kind, l.Quantity)), Is.EquivalentTo([("Sale", 40m), ("Substandard", 4m), ("SurplusReturned", 5m)]));
        });
        Assert.That(await OwnStatementsAsync(_ownerA, seed.A.Id), Is.Empty);

        await OkAsync(await _coop.PutAsJsonAsync($"{seed.Contract}/settlement-statements/{a.Id}", new
        {
            rowVersion = a.RowVersion, excludedInputHandoverLineIds = new[] { seed.A.HandoverLineId }, otherDeductions = new[] { new { description = "Transport", amount = 50_000m } }
        }));
        a = (await StatementsAsync(seed)).Single(s => s.OrchardId == seed.A.Id);
        Assert.That(a.Payable, Is.EqualTo(925_000m));
        await OkAsync(await IssueAsync(seed, a, b));
        a = (await StatementsAsync(seed)).Single(s => s.OrchardId == seed.A.Id);
        b = (await StatementsAsync(seed)).Single(s => s.OrchardId == seed.B.Id);
        Assert.That(new[] { a.Number, b.Number }.All(n => n!.Contains("-BK0", StringComparison.Ordinal)), Is.True);

        // UC-098: the owner sees the own statement without the excluded line, and nobody else's.
        var own = (await OwnStatementsAsync(_ownerA, seed.A.Id)).Single();
        Assert.That(own.GetProperty("deductions").EnumerateArray().Select(d => d.GetProperty("kind").GetString()), Is.EquivalentTo(["ServiceFee", "Other"]));
        Assert.That(own.GetRawText(), Does.Not.Contain("Private Buyer"));
        Assert.That((await _ownerB.GetAsync($"/api/orchards/{seed.A.Id}/settlement-statements")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await AssertErrorAsync(await RespondAsync(_ownerB, seed.B.Id, a, "Confirm"), HttpStatusCode.NotFound, "SettlementStatement.NotFound");
        await AssertErrorAsync(await RespondAsync(_ownerA, seed.A.Id, a, "Dispute"), HttpStatusCode.BadRequest, "SettlementStatement.ReasonRequired");
        await OkAsync(await RespondAsync(_ownerA, seed.A.Id, a, "Dispute", "The transport was not agreed"));
        a = (await StatementsAsync(seed)).Single(s => s.Id == a.Id);
        await AssertErrorAsync(await PayAsync(seed, a), HttpStatusCode.Conflict, "SettlementStatement.NotConfirmed");

        // UC-097 step 5.1: cancel and issue again with a new number; the old one stays in history.
        await OkAsync(await _coop.PostAsJsonAsync($"{seed.Contract}/settlement-statements/{a.Id}/cancel", new { rowVersion = a.RowVersion, reason = "Transport removed" }));
        Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var again = (await StatementsAsync(seed)).Single(s => s.OrchardId == seed.A.Id && s.Status == "Draft");
        Assert.That(again.Payable, Is.EqualTo(675_000m));
        await OkAsync(await IssueAsync(seed, again));
        again = (await StatementsAsync(seed)).Single(s => s.Id == again.Id);
        Assert.That(again.Number, Does.EndWith("-BK03"));
        await OkAsync(await RespondAsync(_ownerA, seed.A.Id, again, "Confirm"));
        again = (await StatementsAsync(seed)).Single(s => s.Id == again.Id);

        // UC-099: payment with a receipt; revenue is what was sold minus the fee, the input advance stays a cost (D8).
        var receipt = await UploadAsync("SettlementPayment", seed.ContractId, "receipt.pdf");
        await OkAsync(await PayAsync(seed, again, receipt));
        again = (await StatementsAsync(seed)).Single(s => s.Id == again.Id);
        Assert.That(again.Status, Is.EqualTo("Paid"));
        Assert.That(again.ReceiptFileName, Is.EqualTo("receipt.pdf"));
        Assert.That((await _coop.GetAsync($"{seed.Contract}/attachments/{again.Receipt}/content")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await RevenueAsync(seed.A.SeasonId), Is.EqualTo([(975_000m, again.Number)]));

        // D5: a return after issue blocks the payment until the statement is issued again.
        await OkAsync(await RespondAsync(_ownerB, seed.B.Id, b, "Confirm"));
        b = (await StatementsAsync(seed)).Single(s => s.Id == b.Id);
        await OkAsync(await ReturnAsync(seed, shipmentId, shipmentLines[seed.B.LotId], 5m));
        Assert.That((await StatementsAsync(seed)).Single(s => s.Id == b.Id).HasUnsettledReturns, Is.True);
        await AssertErrorAsync(await PayAsync(seed, b), HttpStatusCode.Conflict, "SettlementStatement.ReturnNotSettled");

        // D9: a return after payment is settled by an adjustment statement and lowers the revenue.
        await OkAsync(await ReturnAsync(seed, shipmentId, shipmentLines[seed.A.LotId], 2m));
        Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var adjustment = (await StatementsAsync(seed)).Single(s => s.Kind == "Adjustment");
        Assert.That((adjustment.OrchardId, adjustment.Sale, adjustment.Payable, adjustment.Balance), Is.EqualTo((seed.A.Id, -40_000m, 0m, 39_000m)));
        await OkAsync(await IssueAsync(seed, adjustment));
        adjustment = (await StatementsAsync(seed)).Single(s => s.Id == adjustment.Id);
        await OkAsync(await RespondAsync(_ownerA, seed.A.Id, adjustment, "Confirm"));
        adjustment = (await StatementsAsync(seed)).Single(s => s.Id == adjustment.Id);
        await OkAsync(await PayAsync(seed, adjustment));
        Assert.That((await RevenueAsync(seed.A.SeasonId)).Sum(r => r.Amount), Is.EqualTo(936_000m));
        await AssertErrorAsync(await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null), HttpStatusCode.BadRequest, "SettlementStatement.NothingToSettle");
    }

    [Test]
    public async Task Shipment_AboveTolerance_NeedsConfirmation_AndInspectionCannotDropBelowShipped()
    {
        var seed = await SeedAsync(tolerance: 0m);
        await OkAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
        await AssertErrorAsync(await ShipAsync(seed, "GH-02", [(seed.B.LotId, 5m)]), HttpStatusCode.Conflict, "BuyerShipment.AboveTolerance");
        await OkAsync(await ShipAsync(seed, "GH-02", [(seed.B.LotId, 5m)], confirm: true));

        using var lot = await GetAsync(_coop, $"/api/delivery-lots/{seed.B.LotId}");
        using var correction = await _coop.PostAsJsonAsync($"/api/delivery-lots/{seed.B.LotId}/inspection-corrections", new
        {
            rowVersion = lot.RootElement.GetProperty("rowVersion").GetString(), acceptedQuantity = 44m, rejectedQuantity = 5m, reason = "Recount",
            qualityResult = "Recounted", rejectionReason = "Bruised", returnedQuantity = 5m
        });
        await AssertErrorAsync(correction, HttpStatusCode.Conflict, "DeliveryLot.AcceptedBelowShipped");
    }

    [Test]
    public async Task Shipment_ConcurrentRequestsForTheSameLot_NeverShipMoreThanAccepted()
    {
        var seed = await SeedAsync();
        var responses = await Task.WhenAll(ShipAsync(seed, "GH-A", [(seed.A.LotId, 40m)]), ShipAsync(seed, "GH-B", [(seed.A.LotId, 40m)]));
        Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
        await AssertErrorAsync(responses.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.BadRequest, "BuyerShipment.ExceedsUnshipped");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That((await db.ContractItems.AsNoTracking().SingleAsync(i => i.Id == seed.ItemId)).QuantityDeliveredToBuyer, Is.EqualTo(40m));
    }

    // GBR-150: two contracts of the same orchard may both draft the same handover line, but only one statement can deduct it.
    [Test]
    public async Task InputAdvance_IsDeductedInOneStatementOnly_AndReturnsToTheNextAfterCancelling()
    {
        var first = await SeedAsync();
        var second = await SeedAsync(sameOrchards: first);
        foreach (var seed in new[] { first, second })
        {
            await OkAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
            await CompleteAsync(seed);
            Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
        var a1 = (await StatementsAsync(first)).Single(s => s.OrchardId == first.A.Id);
        var a2 = (await StatementsAsync(second)).Single(s => s.OrchardId == first.A.Id);
        Assert.That(a2.Payable, Is.EqualTo(a1.Payable));

        await OkAsync(await IssueAsync(first, a1));
        await AssertErrorAsync(await IssueAsync(second, a2), HttpStatusCode.Conflict, "SettlementStatement.DraftOutdated");
        Assert.That((await _coop.PostAsync(second.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        a2 = (await StatementsAsync(second)).Single(s => s.OrchardId == first.A.Id);
        Assert.That(a2.Payable, Is.EqualTo(a1.Payable + 300_000m));

        a1 = (await StatementsAsync(first)).Single(s => s.Id == a1.Id);
        await OkAsync(await _coop.PostAsJsonAsync($"{first.Contract}/settlement-statements/{a1.Id}/cancel", new { rowVersion = a1.RowVersion, reason = "Wrong price" }));
        Assert.That((await _coop.PostAsync(second.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That((await StatementsAsync(second)).Single(s => s.OrchardId == first.A.Id).Payable, Is.EqualTo(a1.Payable));
    }

    // GBR-124, GBR-149: every lot is paid at the prices in force when the orchard recorded it.
    [Test]
    public async Task Statement_PricesChangedAfterDelivery_PaysEachLotAtItsOwnPrices()
    {
        var seed = await SeedAsync();
        await ChangePricesAsync(seed, new { memberPurchasePrice = 25_000m, serviceFeePerUnit = 200m });
        var later = await AddLotAsync(seed, 10m);
        await ChangePricesAsync(seed, new { downgradedMemberPrice = 1_000m });
        await OkAsync(await ShipAsync(seed, "GH-PRICE", [(seed.A.LotId, 60m), (seed.B.LotId, 40m), (later, 10m)]));
        await CompleteAsync(seed);
        Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));

        using var json = await GetAsync(_coop, seed.Contract + "/settlement-statements");
        var statements = json.RootElement.EnumerateArray().ToDictionary(s => s.GetProperty("memberOrchardId").GetGuid());
        Assert.Multiple(() =>
        {
            Assert.That(Prices(statements[seed.A.Id], "lines", "Sale"), Is.EquivalentTo([(60m, 20_000m), (10m, 25_000m)]));
            Assert.That(Prices(statements[seed.A.Id], "deductions", "ServiceFee"), Is.EquivalentTo([(60m, 500m), (10m, 200m)]));
            Assert.That(Prices(statements[seed.B.Id], "lines", "Substandard"), Is.EquivalentTo([(4m, 5_000m)]));
        });

        static (decimal, decimal)[] Prices(JsonElement statement, string list, string kind) => statement.GetProperty(list).EnumerateArray()
            .Where(l => l.GetProperty("kind").GetString() == kind)
            .Select(l => (l.GetProperty("quantity").GetDecimal(), l.GetProperty("unitPrice").GetDecimal())).ToArray();
    }

    private async Task ChangePricesAsync(Seed seed, object change)
    {
        using var request = await GetAsync(_coop, $"/api/supply-requests/{seed.RequestId}");
        var item = JsonSerializer.SerializeToNode(change)!.AsObject();
        item["id"] = request.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        await OkAsync(await _coop.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = request.RootElement.GetProperty("rowVersion").GetString(), reason = "New market price", items = new[] { item } }));
    }

    // Another inspected lot of orchard A, recorded under the terms in force now.
    private async Task<Guid> AddLotAsync(Seed seed, decimal quantity)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = TimeProvider.System.GetUtcNow();
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seed.A.SeasonId);
        var supply = await db.SupplyRequestItems.Include(i => i.ContractItem).ThenInclude(i => i!.OutputContract).SingleAsync(i => i.OrchardSupplyRequestId == seed.RequestId);
        var allocation = await db.ContractAllocations.SingleAsync(a => a.SupplyRequestItemId == supply.Id && a.MemberOrchardId == seed.A.Id);
        var lot = DeliveryLot.Create($"LOT-{Guid.NewGuid():N}"[..20], seed.A.Id, supply.Id, season.Id, season.ZoneId, seed.Today, quantity, now, season,
            season.Zone!, supply.ContractItem!.OutputContract!, supply, supply.ContractItem, "Collection point", allocation).Value;
        Assert.That(lot.Receive(quantity, null, now, _coopId).IsSuccess, Is.True);
        Assert.That(lot.Inspect(quantity, 0m, "Checked", now, _coopId).IsSuccess, Is.True);
        await db.AddAsync(lot);
        await db.SaveChangesAsync();
        return lot.Id;
    }

    [Test]
    public async Task Prepare_ContractEndedBeforeShipmentsExisted_IsRefused()
    {
        var seed = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ContractItems SET QuantityDeliveredToBuyer = 100 WHERE Id = {seed.ItemId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE OutputContracts SET Status = 2 WHERE Id = {seed.ContractId}");
        }
        await AssertErrorAsync(await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null), HttpStatusCode.Conflict, "SettlementStatement.ShipmentsMissing");
    }

    [Test]
    public async Task Return_ThirtyOneDaysAfterTheEnd_IsRefused()
    {
        var seed = await SeedAsync();
        await OkAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
        await CompleteAsync(seed);
        using var shipments = await GetAsync(_coop, seed.Contract + "/shipments");
        var shipment = shipments.RootElement.EnumerateArray().Single();
        var line = shipment.GetProperty("lines").EnumerateArray().First().GetProperty("id").GetGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE OutputContracts SET CompletedAt = DATEADD(day, -31, CompletedAt) WHERE Id = {seed.ContractId}");
        }
        await AssertErrorAsync(await ReturnAsync(seed, shipment.GetProperty("id").GetGuid(), line, 1m), HttpStatusCode.BadRequest, "BuyerShipment.ReturnPeriodEnded");
    }

    [Test]
    public async Task Job06_RemindsAnIssuedStatement_FromTheNextDayAndAtMostThreeTimes()
    {
        var seed = await SeedAsync();
        await OkAsync(await ShipAsync(seed, "GH-01", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
        await CompleteAsync(seed);
        await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null);
        var statement = (await StatementsAsync(seed)).Single(s => s.OrchardId == seed.A.Id);
        await OkAsync(await IssueAsync(seed, statement));
        foreach (var day in new[] { 0, 1, 1, 2, 3, 4 })
        {
            using var scope = _factory.Services.CreateScope();
            await new SupplyDeadlineReminderCycleExecutor(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>())
                .RunAsync(seed.Today.AddDays(day), DateTimeOffset.UtcNow, CancellationToken.None);
        }
        using var verify = _factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Notifications.AsNoTracking().CountAsync(n => n.EventType == "SettlementStatementReminder" && n.ReferenceRecordId == statement.Id && n.UserId == _ownerAId),
            Is.EqualTo(3));
    }

    [Test]
    public async Task Endpoints_RejectTheWrongRole()
    {
        var seed = await SeedAsync();
        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _ownerA.GetAsync(seed.Contract + "/shipments")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await _ownerA.GetAsync(seed.Contract + "/settlement-statements")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await _ownerA.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await _coop.GetAsync($"/api/orchards/{seed.A.Id}/settlement-statements")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await _coop.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/shipments")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    // UC-095 Step 5.3 and UC-097 Step 2.1: no shipment after the end, no statement while a lot is still open.
    [Test]
    public async Task EndedContract_TakesNoShipment_AndAPendingLotBlocksTheStatements()
    {
        var seed = await SeedAsync();
        await OkAsync(await ShipAsync(seed, "GH-1", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
        await CompleteAsync(seed);
        await AssertErrorAsync(await ShipAsync(seed, "GH-2", [(seed.B.LotId, 1m)]), HttpStatusCode.Conflict, "OutputContract.ContractAlreadyCompleted");

        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE DeliveryLots SET Status={(int)DeliveryLotStatus.Received}, AcceptedQuantity=NULL, RejectedQuantity=NULL, QualityResult=NULL, Grade=NULL, RejectionReason=NULL, DowngradedQuantity=NULL, ReturnedQuantity=NULL, DestroyedQuantity=NULL, InspectedAt=NULL, InspectedBy=NULL WHERE Id={seed.B.LotId}");
        }
        await AssertErrorAsync(await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null), HttpStatusCode.Conflict, "SettlementStatement.LotsPending");
    }

    // UC-097 Step 5.1 and UC-098 Step 4 (MSG-142, MSG-143): the other side is told, without the reason of the cooperative.
    [Test]
    public async Task Statement_CancelAndConfirm_TellTheOtherSide()
    {
        var seed = await SeedAsync();
        await OkAsync(await ShipAsync(seed, "GH-1", [(seed.A.LotId, 60m), (seed.B.LotId, 40m)]));
        await CompleteAsync(seed);
        Assert.That((await _coop.PostAsync(seed.Contract + "/settlement-statements/prepare", null)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        await OkAsync(await IssueAsync(seed, await StatementsAsync(seed)));
        var issued = await StatementsAsync(seed);
        var a = issued.Single(s => s.OrchardId == seed.A.Id);
        var b = issued.Single(s => s.OrchardId == seed.B.Id);
        await OkAsync(await RespondAsync(_ownerA, seed.A.Id, a, "Confirm"));
        await OkAsync(await _coop.PostAsJsonAsync($"{seed.Contract}/settlement-statements/{b.Id}/cancel", new { rowVersion = b.RowVersion, reason = "Wrong fee agreed by phone" }));

        using var scope = _factory.Services.CreateScope();
        var notices = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.AsNoTracking()
            .Where(n => n.ReferenceRecordId == a.Id || n.ReferenceRecordId == b.Id).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(notices.Where(n => n.EventType == "SettlementStatementConfirmed").Select(n => n.UserId), Does.Contain(_coopId));
            Assert.That(notices.Where(n => n.EventType == "SettlementStatementCancelled").Select(n => n.UserId), Is.EqualTo([_ownerBId]));
            Assert.That(notices.Select(n => n.Content), Has.None.Contains("Wrong fee"));
        });
    }

    private async Task<(HttpClient Client, Guid UserId)> LoginAsync(string role)
    {
        var client = _factory.CreateClient();
        var (token, _, _, _, id) = await client.CreateAndLoginUserAsync(_factory, role);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
    }

    // GBR-156: a wrong delivery note is replaced without touching the quantities of the shipment.
    [Test]
    public async Task DeliveryNote_UploadedByMistake_IsReplacedOnTheSameShipment()
    {
        var seed = await SeedAsync();
        await OkAsync(await ShipAsync(seed, "GH-NOTE", [(seed.A.LotId, 10m)], uploads: [await UploadAsync("BuyerShipment", seed.ContractId, "wrong note.pdf")]));
        var wrong = (await DeliveryNotesAsync(seed)).Single();
        var right = await UploadAsync("BuyerShipment", seed.ContractId, "right note.pdf");

        using var response = await _coop.PostAsJsonAsync($"{seed.Contract}/attachments/{wrong.Id}/removal",
            new { reason = "Note of another truck", replacementUploadId = right.Id, replacementUploadRowVersion = right.RowVersion });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await response.Content.ReadAsStringAsync());

        var notes = await DeliveryNotesAsync(seed);
        Assert.That(notes.Select(n => (n.Name, n.Reason)), Is.EquivalentTo(((string, string?)[])[("wrong note.pdf", "Note of another truck"), ("right note.pdf", null)]));
        Assert.That((await _coop.GetAsync($"{seed.Contract}/attachments/{wrong.Id}/content")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await _coop.GetAsync($"{seed.Contract}/attachments/{notes.Single(n => n.Reason is null).Id}/content")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private async Task<(Guid Id, string? Name, string? Reason)[]> DeliveryNotesAsync(Seed seed)
    {
        using var json = await GetAsync(_coop, seed.Contract + "/shipments");
        return json.RootElement.EnumerateArray().Single().GetProperty("documents").EnumerateArray()
            .Select(d => (d.GetProperty("attachmentId").GetGuid(), d.GetProperty("fileName").GetString(), d.GetProperty("removalReason").GetString())).ToArray();
    }

    private async Task<Seed> SeedAsync(decimal tolerance = 10m, Seed? sameOrchards = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = TimeProvider.System.GetVietnamToday();
        var now = TimeProvider.System.GetUtcNow();
        var kg = await PhiHarvestTestData.KgUnitAsync(db);
        var seasons = new List<CropSeason>();
        if (sameOrchards is null)
        {
            seasons.Add((await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _ownerAId, "SETTLE-A")).Season);
            seasons.Add((await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _ownerBId, "SETTLE-B")).Season);
        }
        else
        {
            seasons.Add(await db.CropSeasons.Include(s => s.Zone).Include(s => s.Variety).SingleAsync(s => s.Id == sameOrchards.A.SeasonId));
            seasons.Add(await db.CropSeasons.Include(s => s.Zone).Include(s => s.Variety).SingleAsync(s => s.Id == sameOrchards.B.SeasonId));
        }
        var fruitTypeId = await db.Varieties.Where(v => v.Id == seasons[0].VarietyId).Select(v => v.FruitTypeId).SingleAsync();
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var contract = OutputContract.Create($"ST-{suffix}", "Private Buyer", today.AddDays(-20), today.AddMonths(1)).Value;
        var item = contract.AddItem(fruitTypeId, kg.Id, "Grade A", 100m, 35_000m, today.AddDays(5), tolerancePercent: tolerance).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"SR-{suffix}").Value;
        var supply = request.AddItem(item.Id, 100m, "Grade A", today.AddDays(-10), today.AddDays(5), 20_000m, 5_000m, 500m).Value;
        Assert.That(request.Publish(today.AddDays(-15)).IsSuccess, Is.True);
        await db.AddRangeAsync(contract, request);
        await db.SaveChangesAsync();
        var a = await OrchardAsync(seasons[0], 60m, 60m, 0m, 0m, sameOrchards?.A.HandoverLineId);
        var b = await OrchardAsync(seasons[1], 40m, 45m, 4m, 1m, sameOrchards?.B.HandoverLineId);
        return new Seed(contract.Id, item.Id, request.Id, today, a, b);

        async Task<Orchard> OrchardAsync(CropSeason season, decimal allocated, decimal accepted, decimal substandard, decimal shrinkage, Guid? handoverLineId)
        {
            var zone = season.Zone!;
            var allocation = ContractAllocation.Create(zone.MemberOrchardId, supply.Id, allocated, today.AddDays(-8)).Value;
            var lot = DeliveryLot.Create($"LOT-{Guid.NewGuid():N}"[..20], zone.MemberOrchardId, supply.Id, season.Id, zone.Id, today.AddDays(-2),
                accepted + substandard + shrinkage, now, season, zone, contract, supply, item, "Collection point", allocation).Value;
            Assert.That(lot.Receive(accepted + substandard, null, now, _coopId).IsSuccess, Is.True);
            Assert.That(lot.Inspect(accepted, substandard, "Checked", now, _coopId, rejectionReason: substandard > 0m ? "Small fruit" : null,
                disposition: substandard > 0m ? new RejectionDisposition(substandard, 0m, 0m, null) : null, itemHasDowngradedPrice: true).IsSuccess, Is.True);
            await db.AddRangeAsync(allocation, lot);
            if (handoverLineId is null)
            {
                var tag = Guid.NewGuid().ToString("N")[..10];
                var product = InputProduct.Create($"NPK {tag}", "Fertilizer", "Bag");
                var campaign = InputCampaign.Create($"Campaign {tag}", InputCampaignMode.DemandCollection, "Supplier", today.AddDays(-1),
                    registrationStartDate: today.AddDays(-5)).Value;
                var campaignItem = campaign.AddItem(product.Id, kg.Id, 30_000m).Value;
                Assert.That(campaign.Publish(today.AddDays(-3)).IsSuccess, Is.True);
                var demand = InputDemand.Create(campaign.Id, campaignItem.Id, zone.MemberOrchardId, 10m, today.AddDays(-2), campaign).Value;
                Assert.That(campaign.CloseRegistration(today).IsSuccess, Is.True);
                Assert.That(campaignItem.RecordPurchase(10m, 30_000m).IsSuccess, Is.True);
                Assert.That(campaign.ConfirmPurchase([demand]).IsSuccess, Is.True);
                var handover = InputHandover.Create(campaign.Id, zone.MemberOrchardId, $"HO-{tag}", today).Value;
                var line = handover.AddLine(campaignItem.Id, 10m, 10m, 10m).Value;
                Assert.That(handover.Confirm(_ownerAId, now, new Dictionary<Guid, (decimal, string?)> { [line.Id] = (10m, null) }).IsSuccess, Is.True);
                await db.AddRangeAsync(product, campaign, demand, handover);
                handoverLineId = line.Id;
            }
            await db.SaveChangesAsync();
            return new Orchard(zone.MemberOrchardId, lot.Id, lot.LotCode, season.Id, handoverLineId.Value);
        }
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Task<HttpResponseMessage> ShipAsync(Seed seed, string code, (Guid Lot, decimal Quantity)[] lines, bool confirm = false, Upload[]? uploads = null) =>
        _coop.PostAsJsonAsync(seed.Contract + "/shipments", new
        {
            shipmentCode = code, shipmentDate = Iso(seed.Today), note = "Truck 51C", lines = lines.Select(l => new { deliveryLotId = l.Lot, quantity = l.Quantity }),
            uploadIds = (uploads ?? []).Select(u => u.Id), uploadRowVersions = (uploads ?? []).ToDictionary(u => u.Id.ToString("D"), u => u.RowVersion),
            confirmAboveTolerance = confirm
        });

    private Task<HttpResponseMessage> ReturnAsync(Seed seed, Guid shipmentId, Guid lineId, decimal quantity) =>
        _coop.PostAsJsonAsync($"{seed.Contract}/shipments/{shipmentId}/returns", new
        {
            returnDate = Iso(seed.Today), reasonGroup = "PesticideResidue", note = "Private Buyer refused", lines = new[] { new { shipmentLineId = lineId, quantity } }
        });

    private async Task CompleteAsync(Seed seed)
    {
        var upload = await UploadAsync("FinalDeliveryReceipt", seed.ContractId, "final.pdf");
        using var detail = await GetAsync(_coop, seed.Contract);
        await OkAsync(await _coop.PostAsJsonAsync(seed.Contract + "/complete", new
        {
            rowVersion = detail.RootElement.GetProperty("rowVersion").GetString(), handoverDate = Iso(seed.Today), finalUploadIds = new[] { upload.Id },
            primaryFinalUploadId = upload.Id, uploadRowVersions = new Dictionary<string, string> { [upload.Id.ToString("D")] = upload.RowVersion }
        }));
    }

    private Task<HttpResponseMessage> IssueAsync(Seed seed, params Statement[] statements) =>
        _coop.PostAsJsonAsync(seed.Contract + "/settlement-statements/issue", new { statements = statements.Select(s => new { id = s.Id, rowVersion = s.RowVersion }) });

    private static Task<HttpResponseMessage> RespondAsync(HttpClient owner, Guid orchardId, Statement statement, string action, string? reason = null) =>
        owner.PostAsJsonAsync($"/api/orchards/{orchardId}/settlement-statements/{statement.Id}/response", new { rowVersion = statement.RowVersion, action, reason });

    private Task<HttpResponseMessage> PayAsync(Seed seed, Statement statement, Upload? receipt = null) =>
        _coop.PostAsJsonAsync($"{seed.Contract}/settlement-statements/{statement.Id}/payment", new
        {
            rowVersion = statement.RowVersion, paymentDate = Iso(seed.Today), method = "BankTransfer", reference = "FT-2026-1", receiptUploadId = receipt?.Id,
            receiptUploadRowVersion = receipt?.RowVersion
        });

    private sealed record StatementLine(string Kind, decimal Quantity);

    private sealed record Statement(Guid Id, Guid OrchardId, string Kind, string Status, string? Number, decimal Sale, decimal Payable, decimal Balance,
        bool HasUnsettledReturns, Guid? Receipt, string? ReceiptFileName, StatementLine[] Lines, string RowVersion);

    private async Task<Statement[]> StatementsAsync(Seed seed)
    {
        using var json = await GetAsync(_coop, seed.Contract + "/settlement-statements");
        return json.RootElement.EnumerateArray().Select(s => new Statement(s.GetProperty("id").GetGuid(), s.GetProperty("memberOrchardId").GetGuid(),
            s.GetProperty("kind").GetString()!, s.GetProperty("status").GetString()!, s.GetProperty("statementNumber").GetString(), s.GetProperty("saleAmount").GetDecimal(),
            s.GetProperty("payableAmount").GetDecimal(), s.GetProperty("outstandingBalance").GetDecimal(), s.GetProperty("hasUnsettledReturns").GetBoolean(),
            s.GetProperty("paymentAttachmentId").ValueKind == JsonValueKind.Null ? null : s.GetProperty("paymentAttachmentId").GetGuid(),
            s.GetProperty("paymentAttachmentFileName").GetString(),
            s.GetProperty("lines").EnumerateArray().Select(l => new StatementLine(l.GetProperty("kind").GetString()!, l.GetProperty("quantity").GetDecimal())).ToArray(),
            s.GetProperty("rowVersion").GetString()!)).ToArray();
    }

    private static async Task<JsonElement[]> OwnStatementsAsync(HttpClient owner, Guid orchardId)
    {
        using var json = await GetAsync(owner, $"/api/orchards/{orchardId}/settlement-statements");
        return json.RootElement.GetProperty("items").EnumerateArray().Select(e => e.Clone()).ToArray();
    }

    private async Task<(decimal Amount, string? Reference)[]> RevenueAsync(Guid seasonId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.RevenueTransactions.AsNoTracking().Where(r => r.CropSeasonId == seasonId && r.Source == RevenueSource.CooperativeContract).ToListAsync())
            .Select(r => (r.Amount, r.Reference)).ToArray();
    }

    private sealed record Upload(Guid Id, string RowVersion);

    private async Task<Upload> UploadAsync(string purpose, Guid contractId, string fileName)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nDocument {Guid.NewGuid():N}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        form.Add(new StringContent(purpose), "purpose");
        form.Add(new StringContent(contractId.ToString("D")), "targetContractId");
        using var response = await _coop.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return new Upload(receipt.RootElement.GetProperty("id").GetGuid(), receipt.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private static async Task<JsonDocument> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return JsonDocument.Parse(text);
    }

    private static async Task OkAsync(HttpResponseMessage response) =>
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code), text);
    }

    private sealed class StorageFactory(MemoryStorage storage) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ContractStorage:ServiceUri", "https://hqscarestorage2026.blob.core.windows.net/");
            builder.UseSetting("ContractStorage:Container", "hqscare-qa-staging");
            builder.UseSetting("ContractStorage:OwnedPrefix", $"fe02-qa/{Guid.NewGuid():N}/");
            builder.UseSetting("ContractStorage:CredentialMode", "AzureCli");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IContractFileStorage>();
                services.AddSingleton<IContractFileStorage>(storage);
            });
        }
    }

    private sealed class MemoryStorage : IContractFileStorage
    {
        private readonly ConcurrentDictionary<string, byte[]> _objects = new();

        public async Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, ct);
            _objects[objectKey] = copy.ToArray();
            return new StoredContractFile(objectKey, $"\"{Guid.NewGuid():N}\"", copy.Length);
        }

        public Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct) =>
            Task.FromResult(_objects.TryGetValue(objectKey, out var bytes) ? new ContractFileRead(new MemoryStream(bytes, false), bytes.Length, "application/pdf") : null);

        public Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct)
        {
            _objects.TryRemove(objectKey, out _);
            return Task.CompletedTask;
        }
    }
}
