using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Services;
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

// FE-02 part 1 (AMENDMENT-v0.5 §0–§1): close short and cancel an output contract. Test cases ITC-FE02CS-001..011.
[TestFixture]
[NonParallelizable]
public sealed class OutputContractClosureIntegrationTests
{
    private const string Reason = "Buyer reduced the agreement";
    private static readonly string[] _closeShortHistoryTypes =
        ["OutputContract", "ContractItem", "ContractItem", "OrchardSupplyRequest", "OrchardSupplyRequest", "SupplementaryRequest"];
    private static readonly OutputContractStatus[] _legacyStatuses = [OutputContractStatus.Open, OutputContractStatus.Completed];
    private MemoryStorage _storage = null!;
    private StorageFactory _factory = null!;
    private HttpClient _client = null!;
    private HttpClient _owner = null!;
    private Guid _actorId;
    private Guid _ownerId;

    [SetUp]
    public async Task SetUp()
    {
        _storage = new MemoryStorage();
        _factory = new StorageFactory(_storage);
        _client = _factory.CreateClient();
        var (token, _, _, _, actorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _actorId = actorId;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _owner = _factory.CreateClient();
        var (ownerToken, _, _, _, ownerId) = await _owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _ownerId = ownerId;
        _owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        _owner.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task CloseShort_WithReceipt_EndsContractClosesDependentsAndNotifiesOwner()
    {
        var seed = await SeedAsync();
        var upload = await UploadFinalAsync(seed.ContractId, "biên bản đóng thiếu.pdf");

        using var response = await PostCloseShortAsync(seed, [upload], upload.Id);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().Include(c => c.ContractItems).SingleAsync(c => c.Id == seed.ContractId);
        var requests = await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.OutputContractId == seed.ContractId).ToListAsync();
        var supplementary = await db.SupplementaryRequests.AsNoTracking().SingleAsync(s => s.Id == seed.SupplementaryId);
        var finals = await db.Set<Attachment>().AsNoTracking()
            .Where(a => a.EntityId == seed.ContractId && a.DocumentKind == DocumentKind.FinalDeliveryReceipt).ToListAsync();
        var uploadStatus = await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id = {upload.Id}").SingleAsync();
        var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.ChangedBy == _actorId && h.Reason == Reason).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("ClosedShort"));
            Assert.That(root.GetProperty("closureReason").GetString(), Is.EqualTo(Reason));
            Assert.That(root.GetProperty("closedAt").GetDateTimeOffset(), Is.EqualTo(contract.ClosedAt));
            Assert.That(root.GetProperty("rowVersion").GetString(), Is.EqualTo(Convert.ToBase64String(contract.RowVersion)));
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(contract.CompletedAt, Is.Null);
            Assert.That(contract.PrimaryFinalAttachmentId, Is.EqualTo(finals.Single().Id));
            Assert.That(contract.ContractItems.Single(i => i.Id == seed.FirstItemId).QuantityDeliveredToBuyer, Is.EqualTo(60m));
            Assert.That(contract.ContractItems.Single(i => i.Id == seed.SecondItemId).QuantityDeliveredToBuyer, Is.EqualTo(50m));
            Assert.That(requests.Select(r => r.Status), Is.All.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(requests.Select(r => r.ClosureReason), Is.All.EqualTo(Reason));
            Assert.That(supplementary.Status, Is.EqualTo(SupplementaryRequestStatus.Closed));
            Assert.That(uploadStatus, Is.EqualTo("Claimed"));
            Assert.That(histories.Select(h => h.EntityType), Is.EquivalentTo(_closeShortHistoryTypes));
        });

        // MSG-94: one job for the published request; the involved owner can open the closed request it points to.
        var eventId = await db.Database.SqlQuery<Guid>($"""
            SELECT EventId AS [Value] FROM Fe02NotificationJobs WHERE TargetId={seed.PublishedRequestId} AND EventKind='OutputContractEnded'
            """).SingleAsync();
        var recipients = await db.Database.SqlQuery<Guid>($"SELECT RecipientId AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId}")
            .ToListAsync();
        Assert.That(recipients, Is.EqualTo(new[] { _ownerId }));
        await DrainAsync(eventId);
        var notification = await db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == _ownerId && n.EventType == "OutputContractEnded");
        using var opened = await _owner.PostAsync($"/api/notifications/{notification.Id}/open", null);
        var openedText = await opened.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(notification.ReferenceRecordId, Is.EqualTo(seed.PublishedRequestId));
            Assert.That(opened.StatusCode, Is.EqualTo(HttpStatusCode.OK), openedText);
            Assert.That(openedText, Does.Contain("Closed").And.Not.Contain(Reason).And.Not.Contain("Private Buyer"));
        });
    }

    [Test]
    public async Task CloseShort_WithoutDocuments_EndsWithoutAttachments()
    {
        var seed = await SeedAsync();

        using var response = await PostCloseShortAsync(seed, [], null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().SingleAsync(c => c.Id == seed.ContractId);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
            Assert.That(body.RootElement.GetProperty("finalAttachmentIds").GetArrayLength(), Is.Zero);
        });
    }

    [Test]
    public async Task CloseShort_LotAwaitingInspection_Returns400AndChangesNothing()
    {
        var seed = await SeedAsync(pendingLot: true);
        var upload = await UploadFinalAsync(seed.ContractId, "final.pdf");

        using var response = await PostCloseShortAsync(seed, [upload], upload.Id);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "OutputContract.DeliveryLotAwaitingInspection");
        await AssertStillOpenAsync(seed);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id = {upload.Id}").SingleAsync(),
            Is.EqualTo("Staged"));
    }

    [Test]
    public async Task Cancel_WithoutLots_CancelsAndClosesRequests()
    {
        var seed = await SeedAsync(withLots: false);

        using var response = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = Convert.ToBase64String(seed.RowVersion), reason = Reason });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().SingleAsync(c => c.Id == seed.ContractId);
        var requests = await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.OutputContractId == seed.ContractId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Cancelled));
            Assert.That(contract.ClosureReason, Is.EqualTo(Reason));
            Assert.That(contract.HandoverDate, Is.Null);
            Assert.That(requests.Select(r => r.Status), Is.All.EqualTo(SupplyRequestStatus.Closed));
        });
    }

    [Test]
    public async Task Cancel_WithLots_Returns409AndChangesNothing()
    {
        var seed = await SeedAsync();

        using var response = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = Convert.ToBase64String(seed.RowVersion), reason = Reason });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "OutputContract.ContractHasDeliveryLots");
        await AssertStillOpenAsync(seed);
    }

    [Test]
    public async Task EndedContract_RejectsFe02Mutations()
    {
        var seed = await SeedAsync();
        using (var closed = await PostCloseShortAsync(seed, [], null))
        {
            Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await closed.Content.ReadAsStringAsync());
        }

        var rowVersion = await CurrentRowVersionAsync(seed.ContractId);
        var today = seed.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var form = UploadForm("FinalDeliveryReceipt", seed.ContractId, "late.pdf");
        using var upload = await _client.PostAsync("/api/contract-document-uploads", form);
        using var supply = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/supply-requests", new
        {
            requestCode = "LATE-" + Guid.NewGuid().ToString("N")[..8], notes = (string?)null,
            items = new[] { new { contractItemId = seed.FirstItemId, quantityNeeded = 1m, qualityCriteria = "A", responseDeadline = today, deliveryDeadline = today, memberPurchasePrice = 1m } }
        });
        using var supplementary = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/items/{seed.FirstItemId}/supplementary-requests", new
        {
            recipients = new[] { new { memberOrchardId = seed.OrchardId, additionalQuantity = 5m } }, deliveryDeadline = today,
            responseInformation = "Warehouse", notes = (string?)null
        });
        using var preview = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/allocations/preview", new
        {
            pairs = new[] { new { supplyRequestItemId = seed.SupplyItemId, memberOrchardId = seed.OrchardId, quantity = 10m } }
        });
        using var cancel = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel", new { rowVersion, reason = Reason });
        using var closeAgain = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/close-short", CloseShortBody(seed, [], null, rowVersion));
        var lateHarvestId = await PhiHarvestTestData.SeedHarvestAsync(_factory, seed.SeasonId, seed.Today.AddDays(-1));
        using var lot = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/delivery-lots", new
        {
            lotCode = "LATE-" + Guid.NewGuid().ToString("N")[..8], supplyRequestItemId = seed.SupplyItemId, cropSeasonId = seed.SeasonId,
            zoneId = seed.ZoneId, harvestRecordId = lateHarvestId, supplementaryRequestId = (Guid?)null, deliveryDate = today,
            deliveredQuantity = 1m, deliveryInformation = "Late lot"
        });

        await AssertProblemAsync(upload, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(supply, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(supplementary, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(preview, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(cancel, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(closeAgain, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(lot, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
    }

    [Test]
    public async Task ClosureEndpoints_RejectOwnerAnonymousStaleMissingAndInvalidReason()
    {
        var seed = await SeedAsync();
        using var anonymous = _factory.CreateClient();
        var stale = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);

        using var ownerClose = await _owner.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/close-short", CloseShortBody(seed, [], null));
        using var anonymousCancel = await anonymous.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = Convert.ToBase64String(seed.RowVersion), reason = Reason });
        using var staleClose = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/close-short", CloseShortBody(seed, [], null, stale));
        using var missingCancel = await _client.PostAsJsonAsync($"/api/output-contracts/{Guid.NewGuid()}/cancel",
            new { rowVersion = Convert.ToBase64String(seed.RowVersion), reason = Reason });
        using var noReason = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = Convert.ToBase64String(seed.RowVersion), reason = "   " });

        await AssertProblemAsync(ownerClose, HttpStatusCode.Forbidden, "Auth.Forbidden");
        await AssertProblemAsync(anonymousCancel, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        await AssertProblemAsync(staleClose, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemAsync(missingCancel, HttpStatusCode.NotFound, "OutputContract.NotFound");
        await AssertValidationAsync(noReason, "OutputContract.Reason.Required");
        await AssertStillOpenAsync(seed);
    }

    [Test]
    public async Task Upgrade_LegacyContractsAndRequests_StayValidAndClosureMetadataIsEnforced()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, "20261204185103_ExpandNormalizedNameKeys");
        var day = new DateOnly(2026, 11, 20);
        var now = new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        var openId = Guid.NewGuid();
        var completedId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO OutputContracts (Id,ContractCode,BuyerName,SigningDate,ExpiryDate,Status,CreatedAt)
                VALUES ({openId},{"LEGACY-OPEN"},{"Legacy Buyer"},{day},{day.AddMonths(1)},{1},{now}),
                       ({completedId},{"LEGACY-DONE"},{"Legacy Buyer"},{day},{day.AddMonths(1)},{2},{now});
                INSERT INTO OrchardSupplyRequests (Id,OutputContractId,RequestCode,Status,PublishedDate,CreatedAt)
                VALUES ({requestId},{openId},{"LEGACY-REQ"},{2},{day},{now});
                """);
            await lease.MigrateAsync(ct);

            await using var readDb = new ApplicationDbContext(options);
            var contracts = await readDb.OutputContracts.AsNoTracking().Where(c => c.Id == openId || c.Id == completedId).ToListAsync();
            var request = await readDb.OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == requestId);
            Assert.Multiple(() =>
            {
                Assert.That(contracts.Select(c => c.Status), Is.EquivalentTo(_legacyStatuses));
                Assert.That(contracts.All(c => c.ClosureReason is null && c.ClosedAt is null), Is.True);
                Assert.That(request.Status, Is.EqualTo(SupplyRequestStatus.Published));
                Assert.That(request.ClosedAt, Is.Null);
            });
            await using var transaction = await readDb.Database.BeginTransactionAsync();
            var missingReason = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                readDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE OutputContracts SET Status=3 WHERE Id={openId}"));
            Assert.That(missingReason!.Message, Does.Contain("CK_OutputContracts_ClosureMetadata"));
            await transaction.RollbackAsync();
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.MigrateAsync(ct);
        }
    }

    internal sealed record Seed(Guid ContractId, Guid FirstItemId, Guid SecondItemId, byte[] RowVersion, DateOnly Today, Guid OrchardId,
        Guid SupplyItemId, Guid SeasonId, Guid ZoneId, Guid PublishedRequestId, Guid SupplementaryId);

    internal sealed record Upload(Guid Id, string RowVersion);

    // Item 1 requires 100 and has 60 accepted; item 2 requires 50 and has 50 accepted. One published and one draft request,
    // one allocation and one open supplementary request for the owner's orchard.
    private async Task<Seed> SeedAsync(bool withLots = true, bool pendingLot = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _ownerId, "CLOSE");
        var today = clock.GetVietnamToday();
        var now = clock.GetUtcNow();
        var contract = OutputContract.Create($"CS-{Guid.NewGuid():N}", "Private Buyer", today.AddDays(-5), today.AddMonths(1)).Value;
        var kg = await PhiHarvestTestData.KgUnitAsync(db);
        var first = contract.AddItem(variety.FruitTypeId, kg.Id, "Grade A", 100m, 10m, today.AddDays(10), variety.Id).Value;
        var second = contract.AddItem(variety.FruitTypeId, kg.Id, "Grade B", 50m, 10m, today.AddDays(10), variety.Id).Value;
        var published = OrchardSupplyRequest.Create(contract.Id, $"RP-{Guid.NewGuid():N}").Value;
        var firstSupply = published.AddItem(first.Id, 100m, "Grade A", today.AddDays(2), today.AddDays(10)).Value;
        var secondSupply = published.AddItem(second.Id, 50m, "Grade B", today.AddDays(2), today.AddDays(10)).Value;
        Assert.That(published.Publish(today.AddDays(-1)).IsSuccess, Is.True);
        var draft = OrchardSupplyRequest.Create(contract.Id, $"RD-{Guid.NewGuid():N}").Value;
        var firstAllocation = ContractAllocation.Create(orchard.Id, firstSupply.Id, 100m, today).Value;
        var secondAllocation = ContractAllocation.Create(orchard.Id, secondSupply.Id, 50m, today).Value;
        var extra = SupplementaryRequest.Create(first.Id, orchard.Id, 10m, today, today.AddDays(5), 60m, 100m, "Deliver to the warehouse").Value;
        await db.AddRangeAsync(contract, published, draft, firstAllocation, secondAllocation, extra);
        await db.SaveChangesAsync();
        if (withLots)
        {
            await db.AddRangeAsync(
                Lot(firstSupply, first, firstAllocation, 60m, inspected: true),
                Lot(secondSupply, second, secondAllocation, 50m, inspected: true));
            if (pendingLot)
            {
                await db.AddAsync(Lot(firstSupply, first, firstAllocation, 5m, inspected: false));
            }
            await db.SaveChangesAsync();
            await db.Entry(contract).ReloadAsync();
        }

        return new Seed(contract.Id, first.Id, second.Id, contract.RowVersion, today, orchard.Id, firstSupply.Id, season.Id, zone.Id,
            published.Id, extra.Id);

        DeliveryLot Lot(SupplyRequestItem supply, ContractItem item, ContractAllocation allocation, decimal quantity, bool inspected)
        {
            var lot = DeliveryLot.Create($"CL-{Guid.NewGuid():N}", orchard.Id, supply.Id, season.Id, zone.Id, today, quantity, now,
                season, zone, contract, supply, item, "Orchard collection point", allocation).Value;
            if (inspected)
            {
                Assert.That(lot.Receive(quantity, null, now, _actorId).IsSuccess, Is.True);
                Assert.That(lot.Inspect(quantity, 0m, "Accepted", now, _actorId).IsSuccess, Is.True);
            }
            return lot;
        }
    }

    private static object CloseShortBody(Seed seed, IReadOnlyList<Upload> uploads, Guid? primary, string? rowVersion = null) => new
    {
        rowVersion = rowVersion ?? Convert.ToBase64String(seed.RowVersion),
        reason = Reason,
        handoverDate = seed.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        buyerDeliveries = new[] { new { contractItemId = seed.FirstItemId, quantity = 60m }, new { contractItemId = seed.SecondItemId, quantity = 50m } },
        finalUploadIds = uploads.Select(u => u.Id).ToArray(),
        primaryFinalUploadId = primary,
        uploadRowVersions = uploads.ToDictionary(u => u.Id.ToString("D"), u => u.RowVersion)
    };

    private Task<HttpResponseMessage> PostCloseShortAsync(Seed seed, IReadOnlyList<Upload> uploads, Guid? primary) =>
        _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/close-short", CloseShortBody(seed, uploads, primary));

    private async Task<string> CurrentRowVersionAsync(Guid contractId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId).Select(c => c.RowVersion).SingleAsync());
    }

    private async Task DrainAsync(Guid eventId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>();
        var leaseOwner = Guid.NewGuid();
        var expires = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddMinutes(1);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE Fe02NotificationJobs SET Status='Processing',LeaseOwner={leaseOwner},LeaseGeneration=LeaseGeneration+1,LeaseExpiresAt={expires} WHERE EventId={eventId}");
        var generation = await db.Database.SqlQuery<long>($"SELECT LeaseGeneration AS [Value] FROM Fe02NotificationJobs WHERE EventId={eventId}").SingleAsync();
        var result = await dispatcher.ProcessAsync(new Fe02NotificationLease(eventId, leaseOwner, generation), CancellationToken.None);
        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Delivered, Is.EqualTo(1));
    }

    private async Task AssertStillOpenAsync(Seed seed)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.OutputContracts.AsNoTracking().Include(c => c.ContractItems).SingleAsync(c => c.Id == seed.ContractId);
        var requests = await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.OutputContractId == seed.ContractId).ToListAsync();
        var supplementary = await db.SupplementaryRequests.AsNoTracking().SingleAsync(s => s.Id == seed.SupplementaryId);
        var jobs = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={seed.PublishedRequestId} AND EventKind='OutputContractEnded'
            """).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.ClosureReason, Is.Null);
            Assert.That(contract.ContractItems.All(i => i.QuantityDeliveredToBuyer == 0m), Is.True);
            Assert.That(requests.Any(r => r.Status == SupplyRequestStatus.Published), Is.True);
            Assert.That(requests.Any(r => r.Status == SupplyRequestStatus.Closed), Is.False);
            Assert.That(supplementary.Status, Is.EqualTo(SupplementaryRequestStatus.Open));
            Assert.That(jobs, Is.Zero);
        });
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

    private async Task<Upload> UploadFinalAsync(Guid contractId, string fileName)
    {
        using var form = UploadForm("FinalDeliveryReceipt", contractId, fileName);
        using var response = await _client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return new Upload(receipt.RootElement.GetProperty("id").GetGuid(), receipt.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode), text);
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
