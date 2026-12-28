using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

// FE-02 AMENDMENT-v0.6 §3–§5: delivery waits for reconfirmed terms (GBR-132), lots fit what is left of their harvest record
// in kg across contracts (GBR-133, F1), and a harvest cannot be corrected below what lots use (GBR-134).
[TestFixture]
[NonParallelizable]
public class DeliveryHarvestLimitIntegrationTests
{
    private const string Reason = "Buyer asked for a different grade";

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _owner = null!;
    private HttpClient _representative = null!;
    private Guid _ownerId;
    private Guid _representativeId;
    private Hierarchy _hierarchy = null!;

    private sealed record Hierarchy(Guid OrchardId, Guid ZoneId, Guid SeasonId, Guid FruitTypeId, Guid VarietyId, Guid OtherUnitId);

    private sealed record Contract(Guid ContractId, Guid RequestId, Guid SupplyItemId, Guid? CommitmentId, Guid? LegacyLotId);

    [SetUp]
    public async Task SetUpAsync()
    {
        _factory = new CustomWebApplicationFactory();
        _owner = _factory.CreateClient();
        _representative = _factory.CreateClient();
        var (ownerToken, _, _, _, ownerId) = await _owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (representativeToken, _, _, _, representativeId) = await _representative.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        _representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", representativeToken);
        _ownerId = ownerId;
        _representativeId = representativeId;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, otherUnit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "W1LOT");
        _hierarchy = new Hierarchy(orchard.Id, zone.Id, season.Id, variety.FruitTypeId, variety.Id, otherUnit.Id);
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _owner?.Dispose();
        _representative?.Dispose();
        if (_factory is not null) { await _factory.DisposeAsync(); }
    }

    // AC-W1-08, AC-W1-09: a pending reconfirmation warns in allocation, blocks new lots and raises, and lifts once the owner reconfirms.
    [Test]
    public async Task AwaitingReconfirmation_BlocksDeliveryUntilOwnerReconfirms()
    {
        var contract = await SeedContractAsync(MassUnit.Kg, allocated: 50m, required: 40m, commitment: 50m);
        var harvestId = await SeedHarvestAsync(100m);
        var (lotId, lotVersion) = await ReadLotAsync(await CreateLotAsync(contract, harvestId, 10m), HttpStatusCode.Created);

        using (var change = await _representative.PostAsJsonAsync($"/api/supply-requests/{contract.RequestId}/changes", new
        {
            rowVersion = await RequestRowVersionAsync(contract.RequestId), reason = Reason,
            items = new[] { new { id = contract.SupplyItemId, qualityCriteria = "Grade B" } }
        }))
        {
            Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());
        }

        await AssertProblemAsync(await CreateLotAsync(contract, harvestId, 5m), HttpStatusCode.Conflict, "DeliveryLot.TermsReconfirmationRequired");
        await AssertProblemAsync(await UpdateLotAsync(lotId, lotVersion, 11m), HttpStatusCode.Conflict, "DeliveryLot.TermsReconfirmationRequired");
        (_, lotVersion) = await ReadLotAsync(await UpdateLotAsync(lotId, lotVersion, 9m), HttpStatusCode.OK);

        var pairs = new[] { new { supplyRequestItemId = contract.SupplyItemId, memberOrchardId = _hierarchy.OrchardId, quantity = 40m } };
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, contract.SupplyItemId);
        using var preview = await _representative.PostAsJsonAsync($"/api/output-contracts/{contract.ContractId}/allocations/preview", new { pairs });
        var previewText = await preview.Content.ReadAsStringAsync();
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), previewText);
        using var previewJson = JsonDocument.Parse(previewText);
        var warning = previewJson.RootElement.GetProperty("warnings").EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(warning.GetProperty("code").GetString(), Is.EqualTo("ContractAllocation.TermsNotReconfirmed"));
            Assert.That(warning.GetProperty("supplyRequestItemId").GetGuid(), Is.EqualTo(contract.SupplyItemId));
            Assert.That(warning.GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(_hierarchy.OrchardId));
        });
        using var apply = await _representative.PutAsJsonAsync($"/api/output-contracts/{contract.ContractId}/allocations", new
        {
            pairs, snapshotToken = previewJson.RootElement.GetProperty("snapshotToken").GetString(),
            rowVersion = previewJson.RootElement.GetProperty("rowVersion").GetString(), confirmBelowTarget = false, confirmAboveCommitment = false
        });
        Assert.That(apply.StatusCode, Is.EqualTo(HttpStatusCode.OK), "TermsNotReconfirmed needs no confirmation flag. " + await apply.Content.ReadAsStringAsync());
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, _hierarchy.OrchardId);

        using var reconfirm = await _owner.PostAsJsonAsync(
            $"/api/orchards/{_hierarchy.OrchardId}/output-commitments/{contract.CommitmentId}/reconfirm",
            new { termsVersion = 2, rowVersion = await CommitmentRowVersionAsync(contract.CommitmentId!.Value) });
        Assert.That(reconfirm.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reconfirm.Content.ReadAsStringAsync());
        await ReadLotAsync(await CreateLotAsync(contract, harvestId, 5m), HttpStatusCode.Created);
        await ReadLotAsync(await UpdateLotAsync(lotId, lotVersion, 10m), HttpStatusCode.OK);
    }

    // AC-W1-12, AC-W1-13: the harvest is shared by every contract; an edited lot is not counted against itself; cancelling frees its
    // share; the harvest list reports used and remaining kg; a correction may not drop below what lots use.
    [Test]
    public async Task HarvestRemaining_IsSharedAcrossContracts_AndGuardsCorrection()
    {
        var first = await SeedContractAsync(MassUnit.Kg, allocated: 1_000m);
        var second = await SeedContractAsync(MassUnit.Kg, allocated: 1_000m);
        var harvestId = await SeedHarvestAsync(1_000m);

        var (firstLot, firstVersion) = await ReadLotAsync(await CreateLotAsync(first, harvestId, 600m), HttpStatusCode.Created);
        await AssertProblemAsync(await CreateLotAsync(second, harvestId, 400.0001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
        var (secondLot, secondVersion) = await ReadLotAsync(await CreateLotAsync(second, harvestId, 300m), HttpStatusCode.Created);

        await AssertProblemAsync(await UpdateLotAsync(firstLot, firstVersion, 700.0001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
        await ReadLotAsync(await UpdateLotAsync(firstLot, firstVersion, 700m), HttpStatusCode.OK);
        using (var cancel = await _owner.PostAsJsonAsync($"/api/delivery-lots/{secondLot}/cancel", new { rowVersion = secondVersion, reason = "Wrong harvest" }))
        {
            Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancel.Content.ReadAsStringAsync());
        }

        using var list = JsonDocument.Parse(await _owner.GetStringAsync(HarvestRecordTestData.HarvestsUrl(_hierarchy.SeasonId)));
        var listed = list.RootElement.GetProperty("items").EnumerateArray().Single(h => h.GetProperty("id").GetGuid() == harvestId);
        using var detail = JsonDocument.Parse(await _owner.GetStringAsync(HarvestRecordTestData.HarvestUrl(_hierarchy.SeasonId, harvestId)));
        Assert.Multiple(() =>
        {
            Assert.That(listed.GetProperty("deliveredQuantityKg").GetDecimal(), Is.EqualTo(700m), "Cancelled lots are not counted.");
            Assert.That(listed.GetProperty("remainingQuantityKg").GetDecimal(), Is.EqualTo(300m));
            Assert.That(detail.RootElement.GetProperty("deliveredQuantityKg").GetDecimal(), Is.EqualTo(700m));
            Assert.That(detail.RootElement.GetProperty("remainingQuantityKg").GetDecimal(), Is.EqualTo(300m));
        });

        var harvestVersion = detail.RootElement.GetProperty("rowVersion").GetString();
        var harvestUnit = detail.RootElement.GetProperty("measurementUnitId").GetGuid();
        await AssertProblemAsync(await CorrectHarvestAsync(harvestId, harvestUnit, 699.9999m, harvestVersion), HttpStatusCode.Conflict,
            "HarvestRecord.BelowDeliveredQuantity");
        using var corrected = await CorrectHarvestAsync(harvestId, harvestUnit, 700m, harvestVersion);
        Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await corrected.Content.ReadAsStringAsync());
        await AssertProblemAsync(await CreateLotAsync(second, harvestId, 0.0001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
    }

    // AC-W1-12: two lots that each fit alone but not together, sent at once on two contracts; the crop season lock lets one through.
    [Test]
    public async Task ConcurrentLotsOnOneHarvest_OnlyOneFits()
    {
        var first = await SeedContractAsync(MassUnit.Kg, allocated: 1_000m);
        var second = await SeedContractAsync(MassUnit.Kg, allocated: 1_000m);
        var harvestId = await SeedHarvestAsync(1_000m);

        var responses = await Task.WhenAll(CreateLotAsync(first, harvestId, 700m), CreateLotAsync(second, harvestId, 700m));
        try
        {
            var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync()));
            Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.BadRequest]),
                string.Join(" | ", bodies));
            Assert.That(bodies.Single(b => b.Contains("errorCode", StringComparison.Ordinal)), Does.Contain("DeliveryLot.ExceedsHarvestRemaining"));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    // GBR-133, GBR-136: the weighed quantity counts against the harvest, so neither a weighing nor its correction may go above it.
    [Test]
    public async Task Weighing_AboveTheHarvest_IsRefusedUntilTheOwnerCorrectsTheHarvest()
    {
        var contract = await SeedContractAsync(MassUnit.Kg, allocated: 1_000m);
        var harvestId = await SeedHarvestAsync(400m);
        await ReadLotAsync(await CreateLotAsync(contract, harvestId, 200m), HttpStatusCode.Created);
        var (lotId, version) = await ReadLotAsync(await CreateLotAsync(contract, harvestId, 180m), HttpStatusCode.Created);

        await AssertProblemAsync(await WeighAsync(lotId, "receipt", version, 200.0001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
        (_, version) = await ReadLotAsync(await WeighAsync(lotId, "receipt", version, 200m), HttpStatusCode.OK);
        await AssertProblemAsync(await WeighAsync(lotId, "receipt-corrections", version, 201m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");

        using var detail = JsonDocument.Parse(await _owner.GetStringAsync(HarvestRecordTestData.HarvestUrl(_hierarchy.SeasonId, harvestId)));
        using (var corrected = await CorrectHarvestAsync(harvestId, detail.RootElement.GetProperty("measurementUnitId").GetGuid(), 420m,
            detail.RootElement.GetProperty("rowVersion").GetString()))
        {
            Assert.That(corrected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await corrected.Content.ReadAsStringAsync());
        }
        await ReadLotAsync(await WeighAsync(lotId, "receipt-corrections", version, 201m), HttpStatusCode.OK);
    }

    private Task<HttpResponseMessage> WeighAsync(Guid lotId, string action, string rowVersion, decimal quantity) =>
        _representative.PostAsJsonAsync($"/api/delivery-lots/{lotId}/{action}",
            new { rowVersion, receivedQuantity = quantity, weighingNote = "Weighed twice", reason = "Weighed again" });

    // AC-W1-11 (F1): a harvest entered as 1 tonne is 1,000 kg; items in KG or TA are converted; items in other units are refused.
    [Test]
    public async Task MassUnits_ConvertToKilograms_AndOtherUnitsAreRefused()
    {
        var byKg = await SeedContractAsync(MassUnit.Kg, allocated: 2_000m);
        var byQuintal = await SeedContractAsync(MassUnit.Ta, allocated: 20m);
        var byBox = await SeedContractAsync(null, allocated: 20m);
        var harvestId = await SeedHarvestAsync(1m, MassUnit.Tan);

        await AssertProblemAsync(await CreateLotAsync(byBox, harvestId, 1m), HttpStatusCode.BadRequest, "DeliveryLot.HarvestUnitMismatch");
        await AssertProblemAsync(await CreateLotAsync(byKg, harvestId, 1_000.0001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
        await ReadLotAsync(await CreateLotAsync(byKg, harvestId, 990m), HttpStatusCode.Created);
        await AssertProblemAsync(await CreateLotAsync(byQuintal, harvestId, 0.1001m), HttpStatusCode.BadRequest, "DeliveryLot.ExceedsHarvestRemaining");
        await ReadLotAsync(await CreateLotAsync(byQuintal, harvestId, 0.1m), HttpStatusCode.Created);
    }

    // AC-W1-10 (D6): a new lot needs a harvest record; lots created before v0.6 without one, or for an item in another unit, can only be lowered.
    [Test]
    public async Task MissingHarvest_IsRejected_AndLegacyLotsCanOnlyBeLowered()
    {
        var byKg = await SeedContractAsync(MassUnit.Kg, allocated: 50m, legacyLot: 10m);
        var byBox = await SeedContractAsync(null, allocated: 50m, legacyLot: 10m);

        using var missing = await _owner.PostAsJsonAsync($"/api/orchards/{_hierarchy.OrchardId}/delivery-lots", LotBody(byKg, null, 5m));
        var missingText = await missing.Content.ReadAsStringAsync();
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), missingText);
        Assert.That(missingText, Does.Contain("DeliveryLot.Field.Required"));
        Assert.That(missingText, Does.Contain("harvestRecordId").IgnoreCase);

        foreach (var legacy in new[] { byKg.LegacyLotId!.Value, byBox.LegacyLotId!.Value })
        {
            // Without a harvest record there is no PHI evidence, so a legacy lot can be lowered but never raised.
            await AssertProblemAsync(await UpdateLotAsync(legacy, await LotRowVersionAsync(legacy), 20m), HttpStatusCode.Conflict,
                "DeliveryLot.PhiEvidenceInsufficient");
            await ReadLotAsync(await UpdateLotAsync(legacy, await LotRowVersionAsync(legacy), 5m), HttpStatusCode.OK);
        }
    }

    // AC-W1-15 (C5): closing a request only stops new commitments; an orchard with an allocation still delivers.
    [Test]
    public async Task ClosedRequest_AllocatedOrchard_CanStillDeliver()
    {
        var contract = await SeedContractAsync(MassUnit.Kg, allocated: 10m, close: true);
        var harvestId = await SeedHarvestAsync(100m);

        await ReadLotAsync(await CreateLotAsync(contract, harvestId, 5m), HttpStatusCode.Created);
    }

    private enum MassUnit
    {
        Kg,
        Ta,
        Tan
    }

    private static string Code(MassUnit unit) => unit switch
    {
        MassUnit.Kg => "KG",
        MassUnit.Ta => "TA",
        _ => "TAN"
    };

    private static async Task<Unit> MassUnitAsync(ApplicationDbContext db, MassUnit unit)
    {
        if (unit == MassUnit.Kg)
        {
            return await PhiHarvestTestData.KgUnitAsync(db);
        }
        var code = Code(unit);
        var found = await db.Units.SingleOrDefaultAsync(u => u.Code == code);
        if (found is null)
        {
            found = Unit.Create(code, unit == MassUnit.Ta ? "Quintal" : "Tonne");
            db.Units.Add(found);
        }
        return found;
    }

    // One published request with one item ("Grade A", price 5,000) for the test orchard, a positive allocation and, optionally, an
    // active commitment holding the current terms, a lot recorded before v0.6 without a harvest record, and an early closure.
    private async Task<Contract> SeedContractAsync(MassUnit? unit, decimal allocated, decimal required = 100m, decimal? commitment = null,
        decimal? legacyLot = null, bool close = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var today = clock.GetVietnamToday();
        var now = clock.GetUtcNow();
        var unitId = unit is null ? _hierarchy.OtherUnitId : (await MassUnitAsync(db, unit.Value)).Id;
        var suffix = Guid.NewGuid().ToString("N");
        var contract = OutputContract.Create($"W1L-{suffix}", "Private Buyer", today.AddDays(-5), today.AddMonths(1)).Value;
        var item = contract.AddItem(_hierarchy.FruitTypeId, unitId, "Grade A", required, 1000m, today.AddDays(10), _hierarchy.VarietyId).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"W1R-{suffix}"[..20]).Value;
        var supply = request.AddItem(item.Id, required, "Grade A", today.AddDays(2), today.AddDays(10), 5_000m).Value;
        Assert.That(request.Publish(today.AddDays(-1)).IsSuccess, Is.True);
        var allocation = ContractAllocation.Create(_hierarchy.OrchardId, supply.Id, allocated, today).Value;
        await db.AddRangeAsync(contract, request, allocation);
        OutputCommitment? committed = null;
        if (commitment.HasValue)
        {
            committed = OutputCommitment.Create(_hierarchy.OrchardId, supply.Id, commitment.Value, today, now, supply.ResponseDeadline,
                terms: supply.CurrentCommitmentTerms).Value;
            await db.AddAsync(committed);
        }
        DeliveryLot? legacy = null;
        if (legacyLot.HasValue)
        {
            var season = await db.CropSeasons.SingleAsync(s => s.Id == _hierarchy.SeasonId);
            var zone = await db.Zones.SingleAsync(z => z.Id == _hierarchy.ZoneId);
            legacy = DeliveryLot.Create($"W1O-{suffix}", _hierarchy.OrchardId, supply.Id, season.Id, zone.Id, today, legacyLot.Value, now,
                season, zone, contract, supply, item, "Collection point", allocation).Value;
            await db.AddAsync(legacy);
        }
        if (close)
        {
            Assert.That(request.ClosePublished(Reason, now).IsSuccess, Is.True);
        }
        await db.SaveChangesAsync();
        return new Contract(contract.Id, request.Id, supply.Id, committed?.Id, legacy?.Id);
    }

    private Task<Guid> SeedHarvestAsync(decimal entered, MassUnit unit = MassUnit.Kg) =>
        unit == MassUnit.Kg
            ? PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, _hierarchy.SeasonId, _ownerId, _representativeId,
                HarvestRecordTestData.VietnamToday().AddDays(-1), entered)
            : SeedHarvestInUnitAsync(entered, unit);

    private async Task<Guid> SeedHarvestInUnitAsync(decimal entered, MassUnit unit)
    {
        var date = HarvestRecordTestData.VietnamToday().AddDays(-1);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == _hierarchy.SeasonId);
        var massUnit = await MassUnitAsync(db, unit);
        await PhiHarvestTestData.SeedCoverageAsync(db, season, _ownerId, _representativeId, date, nonUse: true);
        var harvest = HarvestRecord.Create(season.Id, season.ZoneId, massUnit.Id, massUnit.Code, date, entered, season);
        Assert.That(harvest.IsSuccess, Is.True, harvest.Error?.Description);
        db.HarvestRecords.Add(harvest.Value);
        await db.SaveChangesAsync();
        return harvest.Value.Id;
    }

    private object LotBody(Contract contract, Guid? harvestId, decimal quantity) => new
    {
        lotCode = $"LOT-{Guid.NewGuid():N}", supplyRequestItemId = contract.SupplyItemId, cropSeasonId = _hierarchy.SeasonId,
        zoneId = _hierarchy.ZoneId, harvestRecordId = harvestId, deliveryDate = HarvestRecordTestData.VietnamToday(),
        deliveredQuantity = quantity, deliveryInformation = "Collection point", confirmAboveAllocation = true
    };

    private Task<HttpResponseMessage> CreateLotAsync(Contract contract, Guid harvestId, decimal quantity) =>
        _owner.PostAsJsonAsync($"/api/orchards/{_hierarchy.OrchardId}/delivery-lots", LotBody(contract, harvestId, quantity));

    private Task<HttpResponseMessage> UpdateLotAsync(Guid lotId, string rowVersion, decimal quantity) =>
        _owner.PutAsJsonAsync($"/api/delivery-lots/{lotId}", new
        {
            rowVersion, reason = "Scale error", deliveryDate = HarvestRecordTestData.VietnamToday(), deliveredQuantity = quantity,
            deliveryInformation = "Collection point", deliveryTripReference = (string?)null, confirmAboveAllocation = true
        });

    private Task<HttpResponseMessage> CorrectHarvestAsync(Guid harvestId, Guid unitId, decimal kilograms, string? rowVersion) =>
        HarvestRecordTestData.PutAsync(_owner, _hierarchy.SeasonId, harvestId, new
        {
            measurementUnitId = unitId, enteredQuantity = kilograms, estimatedDiscardedQuantityKg = (decimal?)null,
            gradeQuantities = Array.Empty<object>(), correctionReason = "Re-weighed", rowVersion
        });

    private static async Task<(Guid Id, string RowVersion)> ReadLotAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.That(response.StatusCode, Is.EqualTo(expected), text);
            using var json = JsonDocument.Parse(text);
            return (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.GetProperty("rowVersion").GetString()!);
        }
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.That(response.StatusCode, Is.EqualTo(status), text);
            using var json = JsonDocument.Parse(text);
            Assert.That(json.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code), text);
        }
    }

    private async Task<string> RequestRowVersionAsync(Guid requestId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.Id == requestId).Select(r => r.RowVersion).SingleAsync());
    }

    private async Task<string> CommitmentRowVersionAsync(Guid commitmentId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OutputCommitments.AsNoTracking().Where(c => c.Id == commitmentId).Select(c => c.RowVersion).SingleAsync());
    }

    private async Task<string> LotRowVersionAsync(Guid lotId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.DeliveryLots.AsNoTracking().Where(l => l.Id == lotId).Select(l => l.RowVersion).SingleAsync());
    }
}
