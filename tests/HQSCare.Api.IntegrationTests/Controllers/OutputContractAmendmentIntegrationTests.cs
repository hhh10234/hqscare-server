using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

// FE-02 AMENDMENT-v0.5 §6 (UC-088, GBR-122): amend an open output contract with reason, appendix and history.
[TestFixture]
[NonParallelizable]
public sealed class OutputContractAmendmentIntegrationTests
{
    private static readonly JsonSerializerOptions _web = new(JsonSerializerDefaults.Web);
    private static readonly string[] _amendmentKind = ["Amendment"];
    private StorageFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new StorageFactory(new MemoryStorage());
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private sealed record Seed(string OwnerToken, Guid OwnerId, Guid ContractId, Guid ItemId, Guid FruitTypeId, Guid VarietyId, Guid UnitId, DateOnly Today,
        string ContractCode, string RequestCode, Guid CountUnitId);

    private async Task<Seed> SeedAsync()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "AMEND");
        var countUnit = unit;
        unit = await db.Units.SingleOrDefaultAsync(u => u.Code == "KG") ?? db.Units.Add(Unit.Create("KG", "Kilogram")).Entity;
        var day = VietnamTime.GetVietnamToday(TimeProvider.System);
        var suffix = Guid.NewGuid().ToString("N");
        var contract = OutputContract.Create($"AM-{suffix}", "Buyer", day, day.AddMonths(2)).Value;
        var item = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 100m, 1000m, day.AddDays(20), variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"AR-{suffix}").Value;
        var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10), 900m).Value;
        request.Publish(day);
        var allocation = ContractAllocation.Create(orchard.Id, supply.Id, 10m, day).Value;
        var lot = DeliveryLot.Create($"AL-{suffix}", orchard.Id, supply.Id, season.Id, zone.Id, day, 8m, DateTimeOffset.UtcNow,
            season, zone, contract, supply, item, "Collection point", allocation).Value;
        Assert.That(lot.Receive(8m, null, DateTimeOffset.UtcNow, ownerId).IsSuccess, Is.True);
        Assert.That(lot.Inspect(8m, 0m, "Good", DateTimeOffset.UtcNow, ownerId).IsSuccess, Is.True);
        await db.AddRangeAsync(contract, request, allocation, lot);
        await db.SaveChangesAsync();
        return new Seed(ownerToken, ownerId, contract.Id, item.Id, variety.FruitTypeId, variety.Id, unit.Id, day, contract.ContractCode,
            request.RequestCode, countUnit.Id);
    }

    private void As(string token) => _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private async Task<string> RowVersionAsync(Guid contractId)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}"));
        return json.RootElement.GetProperty("rowVersion").GetString()!;
    }

    private static object Item(Seed s, decimal required = 100m, DateOnly? deadline = null, Guid? id = null, bool keepId = true, decimal price = 1000m) => new
    {
        id = keepId ? id ?? s.ItemId : (Guid?)null, fruitTypeId = s.FruitTypeId, varietyId = (Guid?)s.VarietyId, unitId = s.UnitId,
        qualityCriteria = "Grade A", grade = (string?)null, requiredQuantity = required, agreedUnitPrice = price,
        deliveryDeadline = deadline ?? s.Today.AddDays(20)
    };

    private static object Body(string rowVersion, object[] items, Guid[]? removed = null, string? reason = "Buyer request",
        Guid? appendix = null, Dictionary<string, string>? versions = null, string buyer = "Buyer") => new
    {
        rowVersion, reason, buyerName = buyer, signingDate = (DateOnly?)null, expiryDate = (DateOnly?)null, notes = (string?)null,
        items, removedItemIds = removed ?? [], appendixUploadId = appendix, uploadRowVersions = versions ?? []
    };

    private Task<HttpResponseMessage> PutAsync(Seed s, object body, DateOnly? signing = null, DateOnly? expiry = null)
    {
        var json = JsonSerializer.SerializeToNode(body, _web)!.AsObject();
        json["signingDate"] = (signing ?? s.Today).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        json["expiryDate"] = (expiry ?? s.Today.AddMonths(2)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return _client.PutAsJsonAsync($"/api/output-contracts/{s.ContractId}", json);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(text, Does.Contain(code));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Amend_WhenInvalidLineFollowsValidLine_LeavesPersistedContractUntouched(bool invalidPrice)
    {
        var s = await SeedAsync();
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(token);
        var version = await RowVersionAsync(s.ContractId);
        var valid = Item(s, required: 20m, keepId: false);
        var invalid = Item(s, required: invalidPrice ? 30m : 0m, keepId: false, price: invalidPrice ? -1m : 1000m);
        var expectedField = invalidPrice ? "items[1].agreedUnitPrice" : "items[1].requiredQuantity";

        using var response = await PutAsync(s, Body(version, [valid, invalid], buyer: "Changed buyer"));
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "OutputContract.Items.InvalidValue");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().Include(c => c.ContractItems)
            .SingleAsync(c => c.Id == s.ContractId);
        var amendmentCount = await db.ContractAmendments.CountAsync(a => a.OutputContractId == s.ContractId);
        var updateCount = await db.ChangeHistories.CountAsync(h => h.EntityId == s.ContractId && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Select(error => error.GetProperty("field").GetString()), Does.Contain(expectedField));
            Assert.That(Convert.ToBase64String(contract.RowVersion), Is.EqualTo(version));
            Assert.That(contract.BuyerName, Is.EqualTo("Buyer"));
            Assert.That(contract.ContractItems.Select(line => line.Id), Is.EqualTo(new[] { s.ItemId }));
            Assert.That(amendmentCount, Is.Zero);
            Assert.That(updateCount, Is.Zero);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Amend_WhenInvalidLineFollowsValidLine_DoesNotLeakIntoNextSave(bool invalidPrice)
    {
        var s = await SeedAsync();
        int trackedAddedLines;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var contract = await db.OutputContracts.Include(c => c.ContractItems).SingleAsync(c => c.Id == s.ContractId);
            var valid = new ContractItemAmendment(null, s.FruitTypeId, s.VarietyId, s.UnitId,
                "Pending line", null, 20m, 1000m, s.Today.AddDays(20));
            var invalid = invalidPrice ? valid with { AgreedUnitPrice = -1m } : valid with { RequiredQuantity = 0m };
            var usage = new Dictionary<Guid, ContractItemUsage>();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                contract.Amend("Rejected buyer", contract.SigningDate, contract.ExpiryDate, contract.Notes,
                    [valid, invalid], [], usage, hasAppendix: false));
            trackedAddedLines = db.ChangeTracker.Entries<ContractItem>().Count(line => line.State == EntityState.Added);

            var kept = valid with { Id = s.ItemId, RequiredQuantity = 120m };
            var retest = contract.Amend("Accepted buyer", contract.SigningDate, contract.ExpiryDate, contract.Notes,
                [kept], [], usage, hasAppendix: false);
            Assert.That(retest.IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        using var verificationScope = _factory.Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await verificationDb.OutputContracts.AsNoTracking().Include(c => c.ContractItems)
            .SingleAsync(c => c.Id == s.ContractId);
        Assert.Multiple(() =>
        {
            Assert.That(trackedAddedLines, Is.Zero);
            Assert.That(saved.BuyerName, Is.EqualTo("Accepted buyer"));
            Assert.That(saved.ContractItems.Select(line => line.Id), Is.EqualTo(new[] { s.ItemId }));
            Assert.That(saved.ContractItems.Single(line => line.Id == s.ItemId).RequiredQuantity, Is.EqualTo(120m));
        });
    }

    [Test]
    public async Task Amend_ValidatesUsage_RecordsHistoryAppendixAndNotifiesSuppliers()
    {
        var s = await SeedAsync();
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(htxToken);
        var version = await RowVersionAsync(s.ContractId);

        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s)], reason: " ")), HttpStatusCode.BadRequest, "OutputContract.Reason.Required");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s)])), HttpStatusCode.BadRequest, "OutputContract.NoChanges");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, required: 7m)])), HttpStatusCode.BadRequest, "ContractItem.RequiredBelowAccepted");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, deadline: s.Today.AddDays(9))])), HttpStatusCode.Conflict, "ContractItem.InUse");
        using var pastDeadline = await PutAsync(s, Body(version, [Item(s, deadline: s.Today.AddDays(-1))]));
        await AssertProblemAsync(pastDeadline, HttpStatusCode.BadRequest, "OutputContract.DeliveryDeadline.InPast");
        using (var problem = JsonDocument.Parse(await pastDeadline.Content.ReadAsStringAsync()))
        {
            Assert.That(problem.RootElement.GetProperty("validationErrors")[0].GetProperty("field").GetString(),
                Is.EqualTo("items[0].deliveryDeadline"));
        }
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, keepId: false)], [s.ItemId])), HttpStatusCode.Conflict, "ContractItem.InUse");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, id: Guid.NewGuid())])), HttpStatusCode.NotFound, "ContractItem.NotFound");

        using (var invalid = UploadForm("Amendment", null))
        {
            await AssertProblemAsync(await _client.PostAsync("/api/contract-document-uploads", invalid), HttpStatusCode.BadRequest, "Attachment.InvalidUploadPurpose");
        }
        var (uploadId, uploadVersion) = await UploadAsync(s.ContractId);
        var amended = await PutAsync(s, Body(version, [Item(s, required: 120m), Item(s, required: 30m, keepId: false)], appendix: uploadId,
            versions: new() { [uploadId.ToString("D")] = uploadVersion }, buyer: "New Buyer"));
        Assert.That(amended.StatusCode, Is.EqualTo(HttpStatusCode.OK), await amended.Content.ReadAsStringAsync());
        Guid addedId;
        string nextVersion;
        using (var json = JsonDocument.Parse(await amended.Content.ReadAsStringAsync()))
        {
            Assert.That(json.RootElement.GetProperty("buyerName").GetString(), Is.EqualTo("New Buyer"));
            var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
            Assert.That(items, Has.Count.EqualTo(2));
            Assert.That(items.Single(i => i.GetProperty("id").GetGuid() == s.ItemId).GetProperty("requiredQuantity").GetDecimal(), Is.EqualTo(120m));
            addedId = items.Single(i => i.GetProperty("id").GetGuid() != s.ItemId).GetProperty("id").GetGuid();
            nextVersion = json.RootElement.GetProperty("rowVersion").GetString()!;
        }
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, required: 130m)])), HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        var removed = await PutAsync(s, Body(nextVersion, [Item(s, required: 120m)], [addedId], reason: "Item dropped", buyer: "New Buyer"));
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await removed.Content.ReadAsStringAsync());

        using (var page = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/amendments?pageSize=10")))
        {
            Assert.That(page.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
            var latest = page.RootElement.GetProperty("items")[0];
            var first = page.RootElement.GetProperty("items")[1];
            Assert.Multiple(() =>
            {
                Assert.That(latest.GetProperty("reason").GetString(), Is.EqualTo("Item dropped"));
                Assert.That(first.GetProperty("reason").GetString(), Is.EqualTo("Buyer request"));
                Assert.That(first.GetProperty("previousValues").GetString(), Does.Contain("\"BuyerName\":\"Buyer\""));
                Assert.That(first.GetProperty("newValues").GetString(), Does.Contain("\"BuyerName\":\"New Buyer\""));
                Assert.That(first.GetProperty("appendixAttachmentId").ValueKind, Is.EqualTo(JsonValueKind.String));
                Assert.That(latest.GetProperty("appendixAttachmentId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            });
        }
        using (var attachments = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{s.ContractId}/attachments")))
        {
            Assert.That(attachments.RootElement.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("documentKind").GetString()),
                Is.EqualTo(_amendmentKind));
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var jobs = await db.Database.SqlQuery<Guid>(
            $"SELECT EventId AS [Value] FROM Fe02NotificationJobs WHERE TargetId={s.ContractId} AND EventKind='OutputContractAmended'").ToListAsync();
        Assert.That(jobs, Has.Count.EqualTo(1), "Only the amendment that changed a supplied item notifies orchard owners.");
        var recipients = await db.Database.SqlQuery<Guid>(
            $"SELECT RecipientId AS [Value] FROM Fe02NotificationRecipients WHERE EventId={jobs[0]}").ToListAsync();
        Assert.That(recipients, Is.EqualTo(new[] { s.OwnerId }));
        // AMENDMENT-v0.6 §6 (F6): template text naming the supply request; no reason and no contract code.
        var detail = await db.Database.SqlQuery<string>(
            $"SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE EventId={jobs[0]}").SingleAsync();
        Assert.That(detail, Is.EqualTo("The cooperative has amended an output contract: 1 item(s) you supply changed in supply request(s) " +
            $"{s.RequestCode}. Check the supply request for the current terms."));
        Assert.That(detail, Does.Not.Contain(s.ContractCode).And.Not.Contain("Buyer request").And.Not.Contain("Item dropped"));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == s.ContractId && h.Action == "Update"), Is.EqualTo(2));

        As(s.OwnerToken);
        Assert.That((await _client.GetAsync($"/api/output-contracts/{s.ContractId}/amendments")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    // UC-088 Step 6 (GBR-133, GBR-158): only what the amendment changes is checked, so an older contract with other units or dates stays editable.
    [Test]
    public async Task Amend_OldUnitAndDates_StayUntilTheyAreChanged()
    {
        var s = await SeedAsync();
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(token);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ContractItems.Where(i => i.Id == s.ItemId).ExecuteUpdateAsync(u => u.SetProperty(i => i.UnitId, s.CountUnitId)
                .SetProperty(i => i.DeliveryDeadline, s.Today.AddMonths(3)));
        }
        var old = s with { UnitId = s.CountUnitId };
        var late = s.Today.AddMonths(3);
        var version = await RowVersionAsync(s.ContractId);
        using var kept = await PutAsync(s, Body(version, [Item(old, deadline: late)], buyer: "Renamed buyer"));
        Assert.That(kept.StatusCode, Is.EqualTo(HttpStatusCode.OK), await kept.Content.ReadAsStringAsync());

        version = await RowVersionAsync(s.ContractId);
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(old, deadline: late), Item(old, keepId: false)])), HttpStatusCode.BadRequest, "OutputContract.Items.UnitNotMass");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(old, deadline: late.AddDays(1))])), HttpStatusCode.BadRequest, "OutputContract.DeliveryDeadline.ExceedsExpiry");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(old, deadline: late)]), signing: s.Today.AddDays(1)), HttpStatusCode.BadRequest, "OutputContract.SigningDate.InFuture");
        await AssertProblemAsync(await PutAsync(s, Body(version, [Item(s, keepId: false)]), expiry: s.Today.AddMonths(1)), HttpStatusCode.BadRequest, "OutputContract.DeliveryDeadline.ExceedsExpiry");
        Assert.That(await RowVersionAsync(s.ContractId), Is.EqualTo(version));
    }

    // UC-088 Steps 6.3 and 6.4 (MSG-13, MSG-73).
    [Test]
    public async Task Amend_StaleOrEndedContract_IsRefused()
    {
        var s = await SeedAsync();
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        As(token);
        using var stale = await PutAsync(s, Body("AAAAAAAAAAE=", [Item(s)], buyer: "Changed buyer"));
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var contract = await db.OutputContracts.Include(c => c.ContractItems).SingleAsync(c => c.Id == s.ContractId);
            Assert.That(contract.CloseShort(s.Today, "The buyer stopped", false, null, DateTimeOffset.UtcNow).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }
        using var ended = await PutAsync(s, Body(await RowVersionAsync(s.ContractId), [Item(s)], buyer: "Changed buyer"));
        await AssertProblemAsync(ended, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().ContractAmendments.AnyAsync(a => a.OutputContractId == s.ContractId), Is.False);
    }

    private async Task<(Guid Id, string RowVersion)> UploadAsync(Guid contractId)
    {
        using var form = UploadForm("Amendment", contractId);
        using var response = await _client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(receipt.RootElement.GetProperty("purpose").GetString(), Is.EqualTo("Amendment"));
        return (receipt.RootElement.GetProperty("id").GetGuid(), receipt.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private static MultipartFormDataContent UploadForm(string purpose, Guid? targetContractId)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nAppendix {Guid.NewGuid():N}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "appendix.pdf");
        form.Add(new StringContent(purpose), "purpose");
        if (targetContractId.HasValue)
        {
            form.Add(new StringContent(targetContractId.Value.ToString("D")), "targetContractId");
        }
        return form;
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
