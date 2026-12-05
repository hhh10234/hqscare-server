using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using Azure.Storage.Blobs;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Storage;

[TestFixture]
[NonParallelizable]
[Category("LiveAzure")]
public class StagedContractUploadsLiveTests
{
    private sealed class LiveFactory(string prefix, bool failFinalization = false, DeleteFinalizationFault? deleteFault = null) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ContractStorage:ServiceUri", "https://hqscarestorage2026.blob.core.windows.net/");
            builder.UseSetting("ContractStorage:Container", "hqscare-qa-staging");
            builder.UseSetting("ContractStorage:OwnedPrefix", prefix);
            builder.UseSetting("ContractStorage:CredentialMode", "AzureCli");
            if (deleteFault is not null)
            {
                builder.ConfigureServices(services => services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(deleteFault));
            }
            if (failFinalization)
            {
                builder.ConfigureServices(services => services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(new FinalizationFault()));
            }
        }
    }

    [Test]
    public async Task Upload_Pdf_RealAzureReceiptAndActorScope()
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_LIVE_AZURE") != "1")
        { Assert.Ignore("Live Azure QA requires explicit opt-in."); }
        var prefix = $"fe02-qa/{Guid.NewGuid():N}/";
        var deletionFault = new DeleteFinalizationFault();
        await using var factory = new LiveFactory(prefix, deleteFault: deletionFault);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var multipart = new MultipartFormDataContent();
        var bytes = "%PDF-1.7\nLive FE02 staged receipt."u8.ToArray();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        multipart.Add(file, "file", "qa.pdf");
        multipart.Add(new StringContent("Commercial"), "purpose");
        try
        {
            var response = await client.PostAsync("/api/contract-document-uploads", multipart);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
            var text = await response.Content.ReadAsStringAsync();
            using var receipt = JsonDocument.Parse(text);
            Assert.Multiple(() =>
            {
                Assert.That(receipt.RootElement.GetProperty("status").GetString(), Is.EqualTo("Staged"));
                Assert.That(receipt.RootElement.GetProperty("fileSize").GetInt64(), Is.EqualTo(bytes.Length));
                Assert.That(receipt.RootElement.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
                Assert.That(text, Does.Not.Contain("blob.core").And.Not.Contain("blobETag").And.Not.Contain("blobObjectKey"));
            });
            Assert.That((await client.GetAsync(response.Headers.Location)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var (foreignToken, _, _, _, _) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
            Assert.That((await client.GetAsync(response.Headers.Location)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var id = receipt.RootElement.GetProperty("id").GetGuid();
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ChangedBy == actor), Is.EqualTo(2));
            var staged = await db.Database.SqlQuery<OwnedBlob>($"SELECT BlobObjectKey AS ObjectKey, BlobETag AS ETag FROM StagedUploads WHERE Id={id} AND UploadedBy={actor}").SingleAsync();
            Assert.That(staged.ObjectKey, Does.StartWith(prefix));
            var container = new BlobServiceClient(new Uri("https://hqscarestorage2026.blob.core.windows.net/"), new AzureCliCredential())
                .GetBlobContainerClient("hqscare-qa-staging");
            var downloaded = await container.GetBlobClient(staged.ObjectKey).DownloadContentAsync();
            Assert.That(downloaded.Value.Content.ToArray(), Is.EqualTo(bytes));
            var inventory = await scope.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IContractFileInventory>()
                .ReadOwnedPageAsync(null, CancellationToken.None);
            Assert.That(inventory.ObjectKeys, Does.Contain(staged.ObjectKey));
            Assert.That(inventory.ObjectKeys.All(k => k.StartsWith(prefix, StringComparison.Ordinal)), Is.True);
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var created = now.AddDays(-3); var expired = now.AddDays(-2);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={created},ExpiresAt={expired} WHERE Id={id}");
            deletionFault.Enabled = true;
            Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IStagedContractUploadCleanup>()
                .CleanupExpiredAsync(CancellationToken.None));
            Assert.That((await container.GetBlobClient(staged.ObjectKey).ExistsAsync()).Value, Is.False);
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleting"));
            deletionFault.Enabled = false;
            using var retry = factory.Services.CreateScope();
            Assert.That(await retry.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IStagedContractUploadCleanup>()
                .CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleted"));
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob), Is.EqualTo(2));
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owned = await db.Database.SqlQuery<OwnedBlob>($"SELECT BlobObjectKey AS ObjectKey, BlobETag AS ETag FROM StagedUploads WHERE UploadedBy={actor} AND BlobObjectKey LIKE {prefix + "%"}").ToListAsync();
            var container = new BlobServiceClient(new Uri("https://hqscarestorage2026.blob.core.windows.net/"), new AzureCliCredential())
                .GetBlobContainerClient("hqscare-qa-staging");
            foreach (var row in owned)
            {
                Assert.That(row.ObjectKey, Does.StartWith(prefix));
                var transitioned = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting' WHERE BlobObjectKey={row.ObjectKey} AND Status IN ('Uploading','Staged')");
                if (transitioned == 1 && row.ETag is not null)
                {
                    await container.GetBlobClient(row.ObjectKey).DeleteIfExistsAsync(conditions: new Azure.Storage.Blobs.Models.BlobRequestConditions { IfMatch = new Azure.ETag(row.ETag) });
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleted' WHERE BlobObjectKey={row.ObjectKey} AND Status='Deleting'");
                }
            }
        }
    }
    [Test]
    public async Task Recovery_RealAzureObjectAfterSqlFailure_ExactMetadataAndIdempotentRetry()
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_LIVE_AZURE") != "1")
        { Assert.Ignore("Live Azure QA requires explicit opt-in."); }
        var prefix = $"fe02-qa/{Guid.NewGuid():N}/";
        await using var factory = new LiveFactory(prefix, failFinalization: true);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7\nReal recovery"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "recovery.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        try
        {
            using var response = await client.PostAsync("/api/contract-document-uploads", form);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var id = await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Uploading"));
            var key = await db.Database.SqlQuery<string>($"SELECT BlobObjectKey AS Value FROM StagedUploads WHERE Id={id}").SingleAsync();
            var reader = scope.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IContractFileMetadataReader>();
            var metadata = await reader.GetMetadataAsync(key, CancellationToken.None);
            Assert.That(metadata, Is.Not.Null);
            Assert.That(await reader.GetMetadataAsync(prefix + Guid.NewGuid().ToString("N"), CancellationToken.None), Is.Null);
            var recovery = scope.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IStagedContractUploadReconciliation>();
            Assert.That(await recovery.ReconcileAsync(id, CancellationToken.None), Is.EqualTo(HQSCare.Application.Common.Interfaces.UploadReconciliationResult.Recovered));
            Assert.That(await recovery.ReconcileAsync(id, CancellationToken.None), Is.EqualTo(HQSCare.Application.Common.Interfaces.UploadReconciliationResult.Unchanged));
            Assert.That((await reader.GetMetadataAsync(key, CancellationToken.None))?.ETag, Is.EqualTo(metadata!.ETag));
            var audit = await db.ChangeHistories.SingleAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob);
            Assert.That(audit.ChangedBy, Is.Null);
            var fruit = HQSCare.Domain.Entities.FruitType.Create("QA fruit " + Guid.NewGuid().ToString("N"));
            var unit = HQSCare.Domain.Entities.Unit.Create("T04-" + Guid.NewGuid().ToString("N"), "QA unit " + Guid.NewGuid().ToString("N"));
            await db.AddRangeAsync(fruit, unit);
#if !NAME_KEY_DROP
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("T04-" + Guid.NewGuid().ToString("N"));
#endif
            await db.SaveChangesAsync();
            using var receiptResponse = await client.GetAsync($"/api/contract-document-uploads/{id}");
            using var receiptJson = JsonDocument.Parse(await receiptResponse.Content.ReadAsStringAsync());
            var version = receiptJson.RootElement.GetProperty("rowVersion").GetString();
            var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(1);
            var command = new HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract.CreateOutputContractCommand
            {
                ContractCode = "T04-" + Guid.NewGuid().ToString("N"),
                BuyerName = "QA buyer",
                SigningDate = today,
                ExpiryDate = today.AddMonths(1),
                Items = [new(fruit.Id, null, unit.Id, "QA quality", null, 10m, 1m, today.AddDays(1))],
                CommercialUploadIds = [id],
                UploadRowVersions = new Dictionary<string, string> { [id.ToString("D")] = version! }
            };
            using var contractResponse = await client.PostAsJsonAsync("/api/output-contracts", command);
            Assert.That(contractResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created), await contractResponse.Content.ReadAsStringAsync());
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Claimed"));
            Assert.That(await db.Set<HQSCare.Domain.Entities.Attachment>().CountAsync(a => a.FileUrl == key && a.UploadedBy == actor), Is.EqualTo(1));
            Assert.That((await reader.GetMetadataAsync(key, CancellationToken.None))?.ETag, Is.EqualTo(metadata.ETag));
            var claimedCreated = TimeProvider.System.GetUtcNow().AddDays(-3);
            var claimedExpired = TimeProvider.System.GetUtcNow().AddDays(-2);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={claimedCreated},ExpiresAt={claimedExpired} WHERE Id={id}");
            Assert.That(await scope.ServiceProvider.GetRequiredService<HQSCare.Application.Common.Interfaces.IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.Zero);
            Assert.That((await reader.GetMetadataAsync(key, CancellationToken.None))?.ETag, Is.EqualTo(metadata.ETag));
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rows = await db.Database.SqlQuery<OwnedBlob>($"SELECT BlobObjectKey AS ObjectKey, BlobETag AS ETag FROM StagedUploads WHERE UploadedBy={actor} AND BlobObjectKey LIKE {prefix + "%"}").ToListAsync();
            var container = new BlobServiceClient(new Uri("https://hqscarestorage2026.blob.core.windows.net/"), new AzureCliCredential()).GetBlobContainerClient("hqscare-qa-staging");
            foreach (var row in rows)
            {
                Assert.That(row.ObjectKey, Does.StartWith(prefix));
                var won = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting' WHERE BlobObjectKey={row.ObjectKey} AND Status IN ('Uploading','Staged') AND AttachmentId IS NULL");
                if (won != 1) { continue; }
                var blob = container.GetBlobClient(row.ObjectKey);
                var properties = await blob.GetPropertiesAsync();
                await blob.DeleteIfExistsAsync(conditions: new Azure.Storage.Blobs.Models.BlobRequestConditions { IfMatch = properties.Value.ETag });
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleted' WHERE BlobObjectKey={row.ObjectKey} AND Status='Deleting'");
            }
        }
    }

    private sealed class DeleteFinalizationFault : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context?.ChangeTracker.Entries<HQSCare.Domain.Entities.ChangeHistory>().Any(e =>
                e.State == EntityState.Added && e.Entity.EntityType == "StagedUpload" && e.Entity.NewValues != null && e.Entity.NewValues.Contains("Deleted", StringComparison.Ordinal)) == true)
            { throw new InvalidOperationException("Injected SQL failure after actual Azure deletion."); }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FinalizationFault : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<HQSCare.Domain.Entities.ChangeHistory>().Any(e => e.State == EntityState.Added &&
                e.Entity.EntityType == "StagedUpload" && e.Entity.Action == "Update" && e.Entity.ActorType == HQSCare.Domain.Enums.ActorType.User &&
                e.Entity.NewValues != null && e.Entity.NewValues.Contains("\"Status\":1", StringComparison.Ordinal)) == true)
            { throw new InvalidOperationException("Injected original uploader SQL finalization failure."); }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class OwnedBlob
    {
        public string ObjectKey { get; set; } = string.Empty;
        public string? ETag { get; set; }
    }
}
