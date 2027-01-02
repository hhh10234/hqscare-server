using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Common.Time;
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

[TestFixture]
[NonParallelizable]
public sealed class OutputContractCompleteIntegrationTests
{
    private MemoryStorage _storage = null!;
    private StorageFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _actorId;

    [SetUp]
    public async Task SetUp()
    {
        _storage = new MemoryStorage();
        _factory = new StorageFactory(_storage);
        _client = _factory.CreateClient();
        var (token, _, _, _, actorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _actorId = actorId;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Complete_Valid_ReturnsCompletedDetailAndPersistsClaimsAndAudit()
    {
        var seed = await SeedAsync();
        var first = await UploadFinalAsync(_client, seed.ContractId, "biên bản 1.pdf");
        var second = await UploadFinalAsync(_client, seed.ContractId, "biên bản 2.pdf");

        using var response = await CompleteAsync(seed, [first, second], second.Id);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        var finalIds = root.GetProperty("finalAttachmentIds").EnumerateArray().Select(e => e.GetGuid()).ToArray();
        var primaryId = root.GetProperty("primaryAttachmentId").GetGuid();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().Include(c => c.ContractItems).SingleAsync(c => c.Id == seed.ContractId);
        var attachments = await db.Set<Attachment>().AsNoTracking().Where(a => a.EntityId == seed.ContractId).ToListAsync();
        var requests = await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.OutputContractId == seed.ContractId).Select(r => r.Status).ToListAsync();
        var uploads = await db.Database.SqlQuery<string>(
            $"SELECT Status AS Value FROM StagedUploads WHERE Id IN ({first.Id}, {second.Id})").ToListAsync();
        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => (h.EntityType == "OutputContract" && h.EntityId == seed.ContractId) || (h.EntityType == "ContractItem" && (h.EntityId == seed.FirstItemId || h.EntityId == seed.SecondItemId)))
            .ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Completed"));
            Assert.That(root.GetProperty("completedAt").GetDateTimeOffset(), Is.EqualTo(contract.CompletedAt));
            Assert.That(root.GetProperty("handoverDate").GetString(), Is.EqualTo(seed.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(root.GetProperty("rowVersion").GetString(), Is.EqualTo(Convert.ToBase64String(contract.RowVersion)));
            Assert.That(root.GetProperty("rowVersion").GetString(), Is.Not.EqualTo(Convert.ToBase64String(seed.RowVersion)));
            Assert.That(finalIds, Has.Length.EqualTo(2));
            Assert.That(finalIds, Does.Contain(primaryId));
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.EqualTo(primaryId));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo(primaryId.ToString("D")));
            Assert.That(contract.ContractItems.Single(i => i.Id == seed.FirstItemId).QuantityDeliveredToBuyer, Is.EqualTo(100m));
            Assert.That(contract.ContractItems.Single(i => i.Id == seed.SecondItemId).QuantityDeliveredToBuyer, Is.EqualTo(50m));
            Assert.That(attachments.Where(a => a.DocumentKind == DocumentKind.FinalDeliveryReceipt).Select(a => a.Id), Is.EquivalentTo(finalIds));
            Assert.That(attachments.Single(a => a.Id == primaryId).FileName, Is.EqualTo("biên bản 2.pdf"));
            Assert.That(uploads, Is.All.EqualTo("Claimed"));
            Assert.That(histories.Count(h => h.EntityType == "OutputContract" && h.Action == "Update"), Is.EqualTo(1));
            // B1 (AMENDMENT-v0.9 §8): completing closes what was still open for the orchards.
            Assert.That(requests, Is.All.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(histories.All(h => h.ChangedBy == _actorId), Is.True);
        });
    }

    [Test]
    public async Task GetDetail_OpenAndCompleted_UseSameExtendedShape()
    {
        var seed = await SeedAsync();
        using (var open = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{seed.ContractId}")))
        {
            Assert.Multiple(() =>
            {
                Assert.That(open.RootElement.GetProperty("completedAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(open.RootElement.GetProperty("primaryAttachmentId").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(open.RootElement.GetProperty("finalAttachmentIds").GetArrayLength(), Is.Zero);
            });
        }

        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
        using var completed = await CompleteAsync(seed, [upload], upload.Id);
        Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completed.Content.ReadAsStringAsync());
        using var returned = JsonDocument.Parse(await completed.Content.ReadAsStringAsync());
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{seed.ContractId}"));

        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(returned.RootElement.EnumerateObject().Select(p => p.Name)));
            Assert.That(detail.RootElement.GetProperty("primaryAttachmentId").GetGuid(), Is.EqualTo(returned.RootElement.GetProperty("primaryAttachmentId").GetGuid()));
            Assert.That(detail.RootElement.GetProperty("completedAt").GetDateTimeOffset(), Is.EqualTo(returned.RootElement.GetProperty("completedAt").GetDateTimeOffset()));
            Assert.That(detail.RootElement.GetProperty("rowVersion").GetString(), Is.EqualTo(returned.RootElement.GetProperty("rowVersion").GetString()));
        });
    }

    [Test]
    public async Task Attachments_AfterCompletion_MarkOnlyThePrimaryReceipt()
    {
        var seed = await SeedAsync();
        var first = await UploadFinalAsync(_client, seed.ContractId, "a.pdf");
        var second = await UploadFinalAsync(_client, seed.ContractId, "b.pdf");
        using var completed = await CompleteAsync(seed, [first, second], first.Id);
        Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completed.Content.ReadAsStringAsync());
        using var returned = JsonDocument.Parse(await completed.Content.ReadAsStringAsync());
        var primaryId = returned.RootElement.GetProperty("primaryAttachmentId").GetGuid();

        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{seed.ContractId}/attachments"));
        var items = list.RootElement.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(2));
            Assert.That(items.Count(i => i.GetProperty("isPrimary").GetBoolean()), Is.EqualTo(1));
            Assert.That(items.Single(i => i.GetProperty("isPrimary").GetBoolean()).GetProperty("id").GetGuid(), Is.EqualTo(primaryId));
            Assert.That(items.All(i => i.GetProperty("documentKind").GetString() == "FinalDeliveryReceipt"), Is.True);
        });
    }

    [TestCase("short", "OutputContract.ContractCompletionConditionsNotMet")]
    [TestCase("pending", "OutputContract.ContractCompletionConditionsNotMet")]
    public async Task Complete_BusinessConditionFails_Returns400AndLeavesEverythingOpen(string variant, string code)
    {
        var seed = await SeedAsync(secondShipped: variant == "short" ? 49m : 50m, pendingLot: variant == "pending");
        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");

        using var response = await CompleteAsync(seed, [upload], upload.Id);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
        await AssertStillOpenAsync(seed, upload.Id);
    }

    [TestCase("otherActor", HttpStatusCode.NotFound, "Attachment.UploadNotFound")]
    [TestCase("otherContract", HttpStatusCode.NotFound, "Attachment.UploadNotFound")]
    [TestCase("commercial", HttpStatusCode.BadRequest, "Attachment.InvalidUploadPurpose")]
    [TestCase("expired", HttpStatusCode.BadRequest, "Attachment.UploadExpired")]
    [TestCase("staleToken", HttpStatusCode.Conflict, "Attachment.UploadConflict")]
    public async Task Complete_ForeignOrInvalidUpload_RejectsWithoutMutation(string variant, HttpStatusCode status, string code)
    {
        var seed = await SeedAsync();
        Upload upload;
        if (variant == "otherActor")
        {
            using var other = _factory.CreateClient();
            var (token, _, _, _, _) = await other.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
            other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            upload = await UploadFinalAsync(other, seed.ContractId, "foreign.pdf");
        }
        else if (variant == "otherContract")
        {
            upload = await UploadFinalAsync(_client, await SeedBareContractAsync(), "other.pdf");
        }
        else if (variant == "commercial")
        {
            upload = await UploadAsync(_client, "Commercial", null, "commercial.pdf");
        }
        else
        {
            upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
            if (variant == "expired")
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt = DATEADD(day, -2, SYSUTCDATETIME()), ExpiresAt = DATEADD(day, -1, SYSUTCDATETIME()) WHERE Id = {upload.Id}");
            }
            else
            {
                upload = upload with { RowVersion = "AAAAAAAAAAE=" };
            }
        }

        using var response = await CompleteAsync(seed, [upload], upload.Id);

        await AssertProblemAsync(response, status, code);
        await AssertStillOpenAsync(seed, upload.Id);
    }

    [Test]
    public async Task Complete_ValidationAndDateBoundaries_FollowCatalog()
    {
        var seed = await SeedAsync();
        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");

        using var empty = await PostCompleteAsync(seed.ContractId, Body(seed, [], null, seed.Today));
        await AssertValidationAsync(empty, "OutputContract.FinalUploadIds.Required");
        using var future = await PostCompleteAsync(seed.ContractId, Body(seed, [upload], upload.Id, seed.Today.AddDays(1)));
        await AssertValidationAsync(future, "OutputContract.HandoverDate.InFuture");
        // GBR-158 replaces A36: goods are not handed over before the contract is signed; the signing day itself is allowed.
        using var beforeSigning = await PostCompleteAsync(seed.ContractId, Body(seed, [upload], upload.Id, seed.SigningDate.AddDays(-1)));
        await AssertValidationAsync(beforeSigning, "OutputContract.HandoverDate.BeforeSigning");
        await AssertStillOpenAsync(seed, upload.Id);

        using var signingDay = await PostCompleteAsync(seed.ContractId, Body(seed, [upload], upload.Id, seed.SigningDate));
        Assert.That(signingDay.StatusCode, Is.EqualTo(HttpStatusCode.OK), await signingDay.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Complete_AlreadyCompletedStaleOrMissing_ReturnsConflictOrNotFound()
    {
        var seed = await SeedAsync();
        var first = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
        using var stale = await CompleteAsync(seed with { RowVersion = [0, 0, 0, 0, 0, 0, 0, 1] }, [first], first.Id);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertStillOpenAsync(seed, first.Id);

        using var completed = await CompleteAsync(seed, [first], first.Id);
        Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completed.Content.ReadAsStringAsync());
        using var again = await CompleteAsync(seed, [first], first.Id);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "OutputContract.ContractAlreadyCompleted");

        using var missing = await CompleteAsync(seed with { ContractId = Guid.NewGuid() }, [first], first.Id);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "OutputContract.NotFound");
    }

    [Test]
    public async Task AfterCompletion_NewFinalUploadAndSupplyRequest_AreRejected()
    {
        var seed = await SeedAsync();
        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
        using var completed = await CompleteAsync(seed, [upload], upload.Id);
        Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completed.Content.ReadAsStringAsync());

        using var form = UploadForm("FinalDeliveryReceipt", seed.ContractId, "late.pdf");
        using var lateUpload = await _client.PostAsync("/api/contract-document-uploads", form);
        await AssertProblemAsync(lateUpload, HttpStatusCode.Conflict, "OutputContract.ContractAlreadyCompleted");
        using var supply = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/supply-requests", new
        {
            requestCode = "LATE-" + Guid.NewGuid().ToString("N")[..8],
            items = new[] { new { contractItemId = seed.FirstItemId, quantityNeeded = 1m, qualityCriteria = "A",
                responseDeadline = seed.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), deliveryDeadline = seed.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), memberPurchasePrice = 1m } }
        });
        await AssertProblemAsync(supply, HttpStatusCode.Conflict, "OutputContract.ContractAlreadyCompleted");
    }

    [Test]
    public async Task Complete_WaitsForContractLock_AndSeesLotCommittedUnderIt()
    {
        var seed = await SeedAsync();
        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
        Task<HttpResponseMessage> completion;
        using (var scope = _factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<IContractTransactionManager>();
            var acquired = await manager.BeginAsync(seed.ContractId);
            Assert.That(acquired.IsSuccess, Is.True);
            await using var held = acquired.Value;
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await AddLotAsync(db, seed, inspected: false);

            completion = CompleteAsync(seed, [upload], upload.Id);
            await Task.Delay(1500);
            Assert.That(completion.IsCompleted, Is.False, "Completion must wait for the contract lock held by the delivery transaction.");
            await held.CommitAsync();
        }

        using var response = await completion;
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "OutputContract.ContractCompletionConditionsNotMet");
        await AssertStillOpenAsync(seed, upload.Id);
    }

    [Test]
    public async Task Complete_RejectsOwnerAndAnonymous()
    {
        var seed = await SeedAsync();
        var upload = await UploadFinalAsync(_client, seed.ContractId, "final.pdf");
        using var owner = _factory.CreateClient();
        var (ownerToken, _, _, _, _) = await owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var anonymous = _factory.CreateClient();

        using var forbidden = await owner.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/complete", Body(seed, [upload], upload.Id, seed.Today));
        using var unauthorized = await anonymous.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/complete", Body(seed, [upload], upload.Id, seed.Today));

        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "Auth.Forbidden");
        await AssertProblemAsync(unauthorized, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        await AssertStillOpenAsync(seed, upload.Id);
    }

    [Test]
    public async Task OpenApi_DeclaresCompleteOperationAndExtendedDetail()
    {
        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/openapi/v1.json"));
        var operation = doc.RootElement.GetProperty("paths").GetProperty("/api/output-contracts/{id}/complete").GetProperty("post");
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        var detail = schemas.GetProperty("OutputContractDetailResponse").GetProperty("properties");

        Assert.Multiple(() =>
        {
            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo("OutputContracts_Complete"));
            Assert.That(operation.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _), Is.True);
            Assert.That(operation.GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), Is.True);
            foreach (var status in _errorStatuses)
            {
                Assert.That(operation.GetProperty("responses").GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True, status);
            }

            Assert.That(detail.TryGetProperty("completedAt", out _), Is.True);
            Assert.That(detail.TryGetProperty("primaryAttachmentId", out _), Is.True);
            Assert.That(detail.TryGetProperty("finalAttachmentIds", out _), Is.True);
        });
    }

    private static readonly string[] _errorStatuses = ["400", "401", "403", "404", "409"];

    internal sealed record Seed(Guid ContractId, Guid FirstItemId, Guid SecondItemId, byte[] RowVersion, DateOnly Today, DateOnly SigningDate,
        Guid OrchardId, Guid SupplyItemId, Guid SeasonId, Guid ZoneId, Guid AllocationId);

    internal sealed record Upload(Guid Id, string RowVersion);

    private async Task<Seed> SeedAsync(decimal secondShipped = 50m, bool pendingLot = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _actorId, "COMPLETE");
        var today = clock.GetVietnamToday();
        var now = clock.GetUtcNow();
        var signing = today.AddDays(-5);
        var contract = OutputContract.Create($"CC-{Guid.NewGuid():N}", "Private Buyer", signing, today.AddMonths(1)).Value;
        var first = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 100m, 10m, today, variety.Id).Value;
        var second = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade B", 50m, 10m, today, variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"RQ-{Guid.NewGuid():N}").Value;
        var firstSupply = request.AddItem(first.Id, 100m, "Grade A", today, today).Value;
        var secondSupply = request.AddItem(second.Id, 60m, "Grade B", today, today).Value;
        var firstAllocation = ContractAllocation.Create(orchard.Id, firstSupply.Id, 200m, today).Value;
        var secondAllocation = ContractAllocation.Create(orchard.Id, secondSupply.Id, 200m, today).Value;
        await db.AddRangeAsync(contract, request, firstAllocation, secondAllocation);
        await db.SaveChangesAsync();
        var lots = new List<DeliveryLot>
        {
            InspectedLot(orchard.Id, firstSupply, season, zone, contract, first, firstAllocation, today, now, 100m),
            InspectedLot(orchard.Id, secondSupply, season, zone, contract, second, secondAllocation, today, now, 50m)
        };
        await db.AddRangeAsync(lots);
        await db.SaveChangesAsync();
        await BuyerShipmentTestData.ShipAsync(db, first.Id, 100m);
        await BuyerShipmentTestData.ShipAsync(db, second.Id, secondShipped);
        await db.Entry(contract).ReloadAsync();
        var seed = new Seed(contract.Id, first.Id, second.Id, contract.RowVersion, today, signing, orchard.Id, firstSupply.Id, season.Id, zone.Id, firstAllocation.Id);
        if (pendingLot)
        {
            await AddLotAsync(db, seed, inspected: false);
            await db.Entry(contract).ReloadAsync();
            seed = seed with { RowVersion = contract.RowVersion };
        }

        return seed;

        DeliveryLot InspectedLot(Guid orchardId, SupplyRequestItem supply, CropSeason cropSeason, Zone cropZone, OutputContract owner,
            ContractItem item, ContractAllocation allocation, DateOnly day, DateTimeOffset at, decimal accepted)
        {
            var lot = DeliveryLot.Create($"QC-{Guid.NewGuid():N}", orchardId, supply.Id, cropSeason.Id, cropZone.Id, day, accepted, at,
                cropSeason, cropZone, owner, supply, item, "Orchard collection point", allocation).Value;
            Assert.That(lot.Receive(accepted, null, at, _actorId).IsSuccess, Is.True);
            Assert.That(lot.Inspect(accepted, 0m, "Accepted", at, _actorId).IsSuccess, Is.True);
            return lot;
        }
    }

    private async Task<Guid> SeedBareContractAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var day = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetVietnamToday();
        var contract = OutputContract.Create($"CO-{Guid.NewGuid():N}", "Other Buyer", day, day.AddMonths(1)).Value;
        db.Add(contract);
        await db.SaveChangesAsync();
        return contract.Id;
    }

    private static async Task AddLotAsync(ApplicationDbContext db, Seed seed, bool inspected)
    {
        var contract = await db.OutputContracts.Include(c => c.ContractItems).SingleAsync(c => c.Id == seed.ContractId);
        var supply = await db.Set<SupplyRequestItem>().SingleAsync(s => s.Id == seed.SupplyItemId);
        var season = await db.Set<CropSeason>().SingleAsync(s => s.Id == seed.SeasonId);
        var zone = await db.Set<Zone>().SingleAsync(z => z.Id == seed.ZoneId);
        var allocation = await db.Set<ContractAllocation>().SingleAsync(a => a.Id == seed.AllocationId);
        var item = contract.ContractItems.Single(i => i.Id == seed.FirstItemId);
        var lot = DeliveryLot.Create($"PD-{Guid.NewGuid():N}", seed.OrchardId, supply.Id, season.Id, zone.Id, seed.Today, 5m,
            DateTimeOffset.UtcNow, season, zone, contract, supply, item, "Orchard collection point", allocation).Value;
        Assert.That(inspected, Is.False);
        db.Add(lot);
        await db.SaveChangesAsync();
    }

    private static MultipartFormDataContent UploadForm(string purpose, Guid? targetContractId, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nFinal {Guid.NewGuid():N}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        form.Add(new StringContent(purpose), "purpose");
        if (targetContractId.HasValue)
        {
            form.Add(new StringContent(targetContractId.Value.ToString("D")), "targetContractId");
        }

        return form;
    }

    private static Task<Upload> UploadFinalAsync(HttpClient client, Guid contractId, string fileName)
        => UploadAsync(client, "FinalDeliveryReceipt", contractId, fileName);

    private static async Task<Upload> UploadAsync(HttpClient client, string purpose, Guid? contractId, string fileName)
    {
        using var form = UploadForm(purpose, contractId, fileName);
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return new Upload(receipt.RootElement.GetProperty("id").GetGuid(), receipt.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private static object Body(Seed seed, IReadOnlyList<Upload> uploads, Guid? primary, DateOnly handoverDate) => new
    {
        rowVersion = Convert.ToBase64String(seed.RowVersion),
        handoverDate = handoverDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        finalUploadIds = uploads.Select(u => u.Id).ToArray(),
        primaryFinalUploadId = primary,
        uploadRowVersions = uploads.ToDictionary(u => u.Id.ToString("D"), u => u.RowVersion)
    };

    private Task<HttpResponseMessage> PostCompleteAsync(Guid contractId, object body)
        => _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/complete", body);

    private Task<HttpResponseMessage> CompleteAsync(Seed seed, IReadOnlyList<Upload> uploads, Guid primary)
        => PostCompleteAsync(seed.ContractId, Body(seed, uploads, primary, seed.Today));

    private async Task AssertStillOpenAsync(Seed seed, Guid uploadId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().Include(c => c.ContractItems).SingleAsync(c => c.Id == seed.ContractId);
        var finals = await db.Set<Attachment>().AsNoTracking().CountAsync(a => a.EntityId == seed.ContractId && a.DocumentKind == DocumentKind.FinalDeliveryReceipt);
        var status = await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id = {uploadId}").SingleAsync();
        var history = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "OutputContract" && h.EntityId == seed.ContractId && h.Action == "Update");
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.CompletedAt, Is.Null);
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
            Assert.That(finals, Is.Zero);
            Assert.That(status, Is.EqualTo("Staged"));
            Assert.That(history, Is.Zero);
        });
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), text);
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray().Select(e => e.GetProperty("code").GetString()), Does.Contain(code));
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
        public ConcurrentDictionary<string, byte[]> Objects { get; } = new();

        public async Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, ct);
            Objects[objectKey] = copy.ToArray();
            return new StoredContractFile(objectKey, $"\"{Guid.NewGuid():N}\"", copy.Length);
        }

        public Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct)
            => Task.FromResult(Objects.TryGetValue(objectKey, out var bytes)
                ? new ContractFileRead(new MemoryStream(bytes, false), bytes.Length, "application/pdf")
                : null);

        public Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct) => Task.CompletedTask;
    }
}
