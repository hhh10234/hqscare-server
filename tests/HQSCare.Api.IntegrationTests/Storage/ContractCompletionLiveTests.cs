using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Storage;

[TestFixture]
[NonParallelizable]
[Category("LiveAzure")]
public sealed class ContractCompletionLiveTests
{
    private const string ServiceUri = "https://hqscarestorage2026.blob.core.windows.net/";
    private const string ContainerName = "hqscare-qa-staging";

    private sealed class LiveFactory(string prefix) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ContractStorage:ServiceUri", ServiceUri);
            builder.UseSetting("ContractStorage:Container", ContainerName);
            builder.UseSetting("ContractStorage:OwnedPrefix", prefix);
            builder.UseSetting("ContractStorage:CredentialMode", "AzureCli");
        }
    }

    [Test]
    public async Task UploadFinalCompleteDownload_RealAzure_MarksPrimaryAndReturnsExactBytes()
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_LIVE_AZURE") != "1")
        {
            Assert.Ignore("Live Azure QA requires explicit opt-in for the approved private containers.");
        }

        var prefix = $"fe02-qa/{Guid.NewGuid():N}/";
        var container = new BlobServiceClient(new Uri(ServiceUri), new AzureCliCredential()).GetBlobContainerClient(ContainerName);
        await using var factory = new LiveFactory(prefix);
        using var client = factory.CreateClient();
        var (token, _, _, _, actorId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var bytes = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nFE02 live completion {Guid.NewGuid():N}");
        try
        {
            Guid contractId, itemId;
            byte[] version;
            DateOnly today;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
                var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actorId, "LIVECOMPLETE");
                today = clock.GetVietnamToday();
                var now = clock.GetUtcNow();
                var contract = OutputContract.Create($"LC-{Guid.NewGuid():N}", "Live buyer", today.AddDays(-5), today.AddMonths(1)).Value;
                var item = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 10m, 1m, today, variety.Id).Value;
                var request = OrchardSupplyRequest.Create(contract.Id, $"RQ-{Guid.NewGuid():N}").Value;
                var supply = request.AddItem(item.Id, 10m, "Grade A", today, today).Value;
                var allocation = ContractAllocation.Create(orchard.Id, supply.Id, 10m, today).Value;
                await db.AddRangeAsync(contract, request, allocation);
                await db.SaveChangesAsync();
                var lot = DeliveryLot.Create($"QC-{Guid.NewGuid():N}", orchard.Id, supply.Id, season.Id, zone.Id, today, 10m, now,
                    season, zone, contract, supply, item, "Orchard collection point", allocation).Value;
                Assert.That(lot.Receive(10m, null, now, actorId).IsSuccess, Is.True);
                Assert.That(lot.Inspect(10m, 0m, "Accepted", now, actorId).IsSuccess, Is.True);
                db.Add(lot);
                await db.SaveChangesAsync();
                contractId = contract.Id;
                itemId = item.Id;
                version = contract.RowVersion;
            }

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "live-final.pdf");
            form.Add(new StringContent("FinalDeliveryReceipt"), "purpose");
            form.Add(new StringContent(contractId.ToString("D")), "targetContractId");
            using var upload = await client.PostAsync("/api/contract-document-uploads", form);
            Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.Created), await upload.Content.ReadAsStringAsync());
            using var receipt = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
            var uploadId = receipt.RootElement.GetProperty("id").GetGuid();
            var uploadVersion = receipt.RootElement.GetProperty("rowVersion").GetString()!;

            using var completed = await client.PostAsJsonAsync($"/api/output-contracts/{contractId}/complete", new
            {
                rowVersion = Convert.ToBase64String(version),
                handoverDate = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                buyerDeliveries = new[] { new { contractItemId = itemId, quantity = 10m } },
                finalUploadIds = new[] { uploadId },
                primaryFinalUploadId = uploadId,
                uploadRowVersions = new Dictionary<string, string> { [uploadId.ToString("D")] = uploadVersion }
            });
            Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completed.Content.ReadAsStringAsync());
            using var detail = JsonDocument.Parse(await completed.Content.ReadAsStringAsync());
            var primaryId = detail.RootElement.GetProperty("primaryAttachmentId").GetGuid();

            using var list = JsonDocument.Parse(await client.GetStringAsync($"/api/output-contracts/{contractId}/attachments"));
            var listed = list.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Multiple(() =>
            {
                Assert.That(listed.GetProperty("id").GetGuid(), Is.EqualTo(primaryId));
                Assert.That(listed.GetProperty("isPrimary").GetBoolean(), Is.True);
                Assert.That(listed.GetProperty("documentKind").GetString(), Is.EqualTo("FinalDeliveryReceipt"));
            });

            using var download = await client.GetAsync($"/api/output-contracts/{contractId}/attachments/{primaryId}/content");
            Assert.That(download.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await download.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes), "Real Azure download must return the claimed final receipt bytes exactly.");
        }
        finally
        {
            // Cleanup only inside this run's QA prefix.
            await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix, CancellationToken.None))
            {
                await container.DeleteBlobIfExistsAsync(blob.Name);
            }
        }
    }
}
