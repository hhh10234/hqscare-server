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
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>AMENDMENT-v0.9 §2 and §3: shipments (UC-095) and buyer returns (UC-096) through the public API.</summary>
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
    public async Task Endpoints_RejectTheWrongRole()
    {
        var seed = await SeedAsync();
        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _ownerA.GetAsync(seed.Contract + "/shipments")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await _coop.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/shipments")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    private async Task<(HttpClient Client, Guid UserId)> LoginAsync(string role)
    {
        var client = _factory.CreateClient();
        var (token, _, _, _, id) = await client.CreateAndLoginUserAsync(_factory, role);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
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
