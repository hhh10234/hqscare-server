using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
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

[TestFixture]
[NonParallelizable]
public sealed class OutputContractAttachmentsIntegrationTests
{
    private MemoryStorage _storage = null!;
    private StorageFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public async Task SetUp()
    {
        _storage = new MemoryStorage();
        _factory = new StorageFactory(_storage);
        _client = _factory.CreateClient();
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task List_ReturnsOnlyThisContractsDocumentsSortedWithSafeFields()
    {
        var contract = await SeedContractAsync();
        var other = await SeedContractAsync();
        var t0 = new DateTimeOffset(2026, 11, 20, 1, 0, 0, TimeSpan.Zero);
        var late = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "late.pdf", t0.AddHours(2));
        var early = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "early.pdf", t0);
        var receipt = await SeedAttachmentAsync(contract, DocumentKind.FinalDeliveryReceipt, "receipt.pdf", t0.AddHours(1));
        await SeedAttachmentAsync(other, DocumentKind.ContractDocument, "foreign.pdf", t0);
        await SeedAttachmentAsync(contract, DocumentKind.CompletionPhoto, "photo.png", t0);

        using var response = await _client.GetAsync($"/api/output-contracts/{contract}/attachments");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.That(items.Select(i => i.GetProperty("id").GetGuid()), Is.EqualTo(new[] { early.Id, receipt.Id, late.Id }));
        var first = items[0];
        Assert.Multiple(() =>
        {
            Assert.That(first.EnumerateObject().Select(p => p.Name),
                Is.EquivalentTo(_dtoFields));
            Assert.That(first.GetProperty("documentKind").GetString(), Is.EqualTo("Commercial"));
            Assert.That(items[1].GetProperty("documentKind").GetString(), Is.EqualTo("FinalDeliveryReceipt"));
            Assert.That(first.GetProperty("fileName").GetString(), Is.EqualTo("early.pdf"));
            Assert.That(first.GetProperty("contentType").GetString(), Is.EqualTo("application/pdf"));
            Assert.That(first.GetProperty("fileSize").GetInt64(), Is.EqualTo(early.FileSize));
            Assert.That(first.GetProperty("isPrimary").GetBoolean(), Is.False);
            Assert.That(body, Does.Not.Contain(early.FileUrl).And.Not.Contain("fileUrl").And.Not.Contain("uploadedBy"));
        });
    }

    [Test]
    public async Task List_PagesWithDefaultsAndRejectsOversizedPage()
    {
        var contract = await SeedContractAsync();
        var t0 = new DateTimeOffset(2026, 11, 20, 1, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 3; i++)
        {
            await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, $"doc{i}.pdf", t0.AddMinutes(i));
        }

        using var defaults = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contract}/attachments"));
        using var paged = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contract}/attachments?pageNumber=2&pageSize=2"));
        using var oversized = await _client.GetAsync($"/api/output-contracts/{contract}/attachments?pageSize=101");

        Assert.Multiple(() =>
        {
            Assert.That(defaults.RootElement.GetProperty("metadata").GetProperty("pageNumber").GetInt32(), Is.EqualTo(1));
            Assert.That(defaults.RootElement.GetProperty("metadata").GetProperty("pageSize").GetInt32(), Is.EqualTo(20));
            Assert.That(paged.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
            Assert.That(paged.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(3));
            Assert.That(paged.RootElement.GetProperty("items")[0].GetProperty("fileName").GetString(), Is.EqualTo("doc2.pdf"));
            Assert.That(oversized.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task List_WhenContractMissing_Returns404()
    {
        using var response = await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/attachments");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "OutputContract.NotFound");
    }

    [Test]
    public async Task Download_StreamsExactBytesAsAttachmentWithSafeHeaders()
    {
        var contract = await SeedContractAsync();
        var attachment = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "Hợp đồng bán.pdf", DateTimeOffset.UtcNow);

        using var response = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{attachment.Id}/content");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Multiple(() =>
        {
            Assert.That(bytes, Is.EqualTo(_storage.Objects[attachment.FileUrl]));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/octet-stream"));
            Assert.That(response.Content.Headers.ContentDisposition?.DispositionType, Is.EqualTo("attachment"));
            Assert.That(response.Content.Headers.ContentDisposition?.FileNameStar, Is.EqualTo("Hợp đồng bán.pdf"));
            Assert.That(response.Content.Headers.ContentLength, Is.EqualTo(bytes.Length));
            Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Does.Contain("nosniff"));
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(response.Headers.CacheControl?.Private, Is.True);
        });
    }

    [Test]
    public async Task Download_WhenAttachmentForeignOrUnknown_Returns404NotFound()
    {
        var contract = await SeedContractAsync();
        var other = await SeedContractAsync();
        var foreign = await SeedAttachmentAsync(other, DocumentKind.ContractDocument, "foreign.pdf", DateTimeOffset.UtcNow);

        using var foreignResponse = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{foreign.Id}/content");
        using var unknownResponse = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{Guid.NewGuid()}/content");

        await AssertProblemAsync(foreignResponse, HttpStatusCode.NotFound, "Attachment.NotFound");
        await AssertProblemAsync(unknownResponse, HttpStatusCode.NotFound, "Attachment.NotFound");
        Assert.That(_storage.Reads, Is.Empty);
    }

    [Test]
    public async Task Download_WhenObjectMissing_Returns404ContentNotFound()
    {
        var contract = await SeedContractAsync();
        var attachment = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "gone.pdf", DateTimeOffset.UtcNow);
        _storage.Objects.TryRemove(attachment.FileUrl, out _);

        using var response = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{attachment.Id}/content");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Attachment.ContentNotFound");
    }

    [Test]
    public async Task Download_WhenStorageFails_Returns500WithoutProviderDetail()
    {
        var contract = await SeedContractAsync();
        var attachment = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "fail.pdf", DateTimeOffset.UtcNow);
        _storage.FailReads = true;

        using var response = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{attachment.Id}/content");

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain(MemoryStorage.FailureText).And.Not.Contain(attachment.FileUrl));
    }

    [Test]
    public async Task Endpoints_RejectOwnerAndAnonymous()
    {
        var contract = await SeedContractAsync();
        var attachment = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "secret.pdf", DateTimeOffset.UtcNow);
        using var owner = _factory.CreateClient();
        var (ownerToken, _, _, _, _) = await owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var anonymous = _factory.CreateClient();

        foreach (var url in new[] { $"/api/output-contracts/{contract}/attachments", $"/api/output-contracts/{contract}/attachments/{attachment.Id}/content" })
        {
            using var ownerResponse = await owner.GetAsync(url);
            using var anonymousResponse = await anonymous.GetAsync(url);
            Assert.That(ownerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), url);
            Assert.That(anonymousResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), url);
        }

        Assert.That(_storage.Reads, Is.Empty);
    }

    // GBR-156: the wrong file leaves the contract with a reason and the right one takes its place.
    [Test]
    public async Task Remove_WithReplacement_SwapsTheFileAndKeepsTheReason()
    {
        var contract = await SeedContractAsync();
        var kept = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "kept.pdf", DateTimeOffset.UtcNow.AddMinutes(-1));
        var wrong = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "wrong.pdf", DateTimeOffset.UtcNow.AddMinutes(-2));
        var (uploadId, version) = await UploadAsync("Commercial", null, "right.pdf");

        using var removed = await RemoveAsync(contract, wrong.Id, " Uploaded another buyer's contract ", uploadId, version);
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await removed.Content.ReadAsStringAsync());

        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contract}/attachments"));
        var items = list.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(items.Select(i => i.GetProperty("fileName").GetString()), Is.EqualTo((string[])["kept.pdf", "right.pdf", "wrong.pdf"]));
            Assert.That(items[1].GetProperty("documentKind").GetString(), Is.EqualTo("Commercial"));
            Assert.That(items[1].GetProperty("removedAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(items[2].GetProperty("removedAt").ValueKind, Is.Not.EqualTo(JsonValueKind.Null));
            Assert.That(items[2].GetProperty("removalReason").GetString(), Is.EqualTo("Uploaded another buyer's contract"));
            Assert.That(items[2].GetProperty("removedByName").GetString(), Is.Not.Empty);
        });
        using var gone = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{wrong.Id}/content");
        await AssertProblemAsync(gone, HttpStatusCode.NotFound, "Attachment.NotFound");
        using var right = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{items[1].GetProperty("id").GetGuid()}/content");
        Assert.That(right.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var again = await RemoveAsync(contract, wrong.Id, "Again");
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "Attachment.AlreadyRemoved");

        using var scope = _factory.Services.CreateScope();
        var history = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Attachment" && h.EntityId == wrong.Id);
        Assert.That((history.Action, history.Reason), Is.EqualTo(("Delete", "Uploaded another buyer's contract")));
        Assert.That(_storage.Objects.ContainsKey(wrong.FileUrl), Is.True, "The stored file stays as evidence; only reading it stops.");
        Assert.That(_storage.Objects.ContainsKey(kept.FileUrl), Is.True);
    }

    [Test]
    public async Task Remove_AmendmentAppendix_IsShownInTheAmendmentHistory()
    {
        var contract = await SeedContractAsync();
        var first = await SeedAttachmentAsync(contract, DocumentKind.ContractAmendment, "appendix-wrong.pdf", DateTimeOffset.UtcNow);
        await SeedAmendmentAsync(contract, first.Id);
        var (uploadId, version) = await UploadAsync("Amendment", contract, "appendix-right.pdf");
        using (var swapped = await RemoveAsync(contract, first.Id, "Wrong appendix", uploadId, version))
        {
            Assert.That(swapped.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await swapped.Content.ReadAsStringAsync());
        }
        var (current, removed) = await AppendixAsync(contract);
        Assert.That((current is not null && current != first.Id, removed), Is.EqualTo((true, false)));

        using (var taken = await RemoveAsync(contract, current!.Value, "No appendix was signed"))
        {
            Assert.That(taken.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await taken.Content.ReadAsStringAsync());
        }
        Assert.That(await AppendixAsync(contract), Is.EqualTo(((Guid?)null, true)));
    }

    [Test]
    public async Task Remove_RefusesProtectedDocumentsAndWrongRequests()
    {
        var contract = await SeedContractAsync();
        var other = await SeedContractAsync();
        var receipt = await SeedAttachmentAsync(contract, DocumentKind.FinalDeliveryReceipt, "handover.pdf", DateTimeOffset.UtcNow);
        var document = await SeedAttachmentAsync(contract, DocumentKind.ContractDocument, "contract.pdf", DateTimeOffset.UtcNow);

        using var protectedKind = await RemoveAsync(contract, receipt.Id, "Wrong file");
        await AssertProblemAsync(protectedKind, HttpStatusCode.BadRequest, "Attachment.RemovalNotAllowed");
        using var blank = await RemoveAsync(contract, document.Id, "  ");
        Assert.That(await blank.Content.ReadAsStringAsync(), Does.Contain("OutputContract.Reason.Required"));
        Assert.That(blank.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var foreign = await RemoveAsync(other, document.Id, "Wrong file");
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "Attachment.NotFound");
        // An appendix upload cannot stand in for a contract document, and a refused request removes nothing.
        var (uploadId, version) = await UploadAsync("Amendment", contract, "appendix.pdf");
        using var wrongPurpose = await RemoveAsync(contract, document.Id, "Wrong file", uploadId, version);
        await AssertProblemAsync(wrongPurpose, HttpStatusCode.BadRequest, "Attachment.InvalidUploadPurpose");
        using var still = await _client.GetAsync($"/api/output-contracts/{contract}/attachments/{document.Id}/content");
        Assert.That(still.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var owner = _factory.CreateClient();
        var (ownerToken, _, _, _, _) = await owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var forbidden = await owner.PostAsJsonAsync($"/api/output-contracts/{contract}/attachments/{document.Id}/removal", new { reason = "Wrong file" });
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.OutputContracts.SingleAsync(c => c.Id == contract);
            Assert.That(entity.Cancel("Buyer left", false, DateTimeOffset.UtcNow).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }
        using var ended = await RemoveAsync(contract, document.Id, "Wrong file");
        await AssertProblemAsync(ended, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
    }

    private Task<HttpResponseMessage> RemoveAsync(Guid contract, Guid attachment, string reason, Guid? uploadId = null, string? version = null) =>
        _client.PostAsJsonAsync($"/api/output-contracts/{contract}/attachments/{attachment}/removal",
            new { reason, replacementUploadId = uploadId, replacementUploadRowVersion = version });

    private async Task<(Guid Id, string RowVersion)> UploadAsync(string purpose, Guid? contract, string fileName)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nDocument {Guid.NewGuid():N}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", fileName);
        form.Add(new StringContent(purpose), "purpose");
        if (contract is { } target)
        {
            form.Add(new StringContent(target.ToString("D")), "targetContractId");
        }
        using var response = await _client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (receipt.RootElement.GetProperty("id").GetGuid(), receipt.RootElement.GetProperty("rowVersion").GetString()!);
    }

    private async Task SeedAmendmentAsync(Guid contract, Guid appendix)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actor = await db.Users.Select(u => u.Id).FirstAsync();
        db.Add(ContractAmendment.Create(contract, actor, DateTimeOffset.UtcNow, "New deadline", "{}", "{}", appendix));
        await db.SaveChangesAsync();
    }

    private async Task<(Guid? Id, bool Removed)> AppendixAsync(Guid contract)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contract}/amendments"));
        var row = json.RootElement.GetProperty("items").EnumerateArray().Single();
        var id = row.GetProperty("appendixAttachmentId");
        return (id.ValueKind == JsonValueKind.Null ? null : id.GetGuid(), row.GetProperty("appendixRemoved").GetBoolean());
    }

    [Test]
    public async Task OpenApi_DeclaresAttachmentListAndBinaryDownload()
    {
        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/openapi/v1.json"));
        var paths = doc.RootElement.GetProperty("paths");
        var list = paths.GetProperty("/api/output-contracts/{id}/attachments").GetProperty("get");
        var download = paths.GetProperty("/api/output-contracts/{id}/attachments/{attachmentId}/content").GetProperty("get");
        var dto = doc.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("AttachmentMetadataResponse");

        Assert.Multiple(() =>
        {
            Assert.That(list.GetProperty("operationId").GetString(), Is.EqualTo("OutputContracts_GetAttachments"));
            Assert.That(download.GetProperty("operationId").GetString(), Is.EqualTo("OutputContracts_GetAttachmentContent"));
            Assert.That(download.GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/octet-stream", out _), Is.True);
            Assert.That(download.GetProperty("responses").GetProperty("404").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
            Assert.That(dto.GetProperty("properties").EnumerateObject().Select(p => p.Name), Is.EquivalentTo(_dtoFields));
        });
    }

    private static readonly string[] _dtoFields = ["id", "documentKind", "fileName", "contentType", "fileSize", "uploadedAt", "isPrimary", "removedAt", "removedByName", "removalReason"];

    private async Task<Guid> SeedContractAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var contract = OutputContract.Create($"AT-{suffix}", "Attachment Buyer", day, day.AddMonths(1)).Value;
        db.Add(contract);
        await db.SaveChangesAsync();
        return contract.Id;
    }

    private async Task<Attachment> SeedAttachmentAsync(Guid contractId, DocumentKind kind, string fileName, DateTimeOffset uploadedAt)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var key = $"attachments/2026/11/{Guid.NewGuid():N}";
        var bytes = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7 {fileName} {key}");
        _storage.Objects[key] = bytes;
        var attachment = Attachment.Create("OutputContract", contractId, FileType.Document, kind, key, fileName,
            "application/pdf", bytes.Length, null, ActorType.User, uploadedAt);
        db.Add(attachment);
        await db.SaveChangesAsync();
        return attachment;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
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
        public const string FailureText = "Injected provider failure with internal detail.";
        public ConcurrentDictionary<string, byte[]> Objects { get; } = new();
        public ConcurrentBag<string> Reads { get; } = [];
        public bool FailReads { get; set; }

        public async Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, ct);
            Objects[objectKey] = copy.ToArray();
            return new StoredContractFile(objectKey, $"\"{Guid.NewGuid():N}\"", copy.Length);
        }

        public Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct)
        {
            Reads.Add(objectKey);
            if (FailReads)
            {
                throw new IOException(FailureText);
            }

            return Task.FromResult(Objects.TryGetValue(objectKey, out var bytes)
                ? new ContractFileRead(new MemoryStream(bytes, false), bytes.Length, "application/pdf")
                : null);
        }

        public Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct) => Task.CompletedTask;
    }
}
