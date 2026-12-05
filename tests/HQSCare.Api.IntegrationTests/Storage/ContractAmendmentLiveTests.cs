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

// FE-02 AMENDMENT-v0.5 §6 (H7): opt-in only; runs against the approved QA container under a per-run prefix.
[TestFixture]
[NonParallelizable]
[Category("LiveAzure")]
public sealed class ContractAmendmentLiveTests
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
    public async Task UploadAppendixAmendDownload_RealAzure_ListsAmendmentAndReturnsExactBytes()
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
        var bytes = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nFE02 live amendment {Guid.NewGuid():N}");
        try
        {
            OutputContract contract;
            ContractItem item;
            DateOnly today;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var (_, _, variety, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actorId, "LIVEAMEND");
                today = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetVietnamToday();
                contract = OutputContract.Create($"LA-{Guid.NewGuid():N}", "Live buyer", today, today.AddMonths(1)).Value;
                item = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 10m, 1m, today.AddDays(5), variety.Id).Value;
                db.Add(contract);
                await db.SaveChangesAsync();
            }

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "live-appendix.pdf");
            form.Add(new StringContent("Amendment"), "purpose");
            form.Add(new StringContent(contract.Id.ToString("D")), "targetContractId");
            using var upload = await client.PostAsync("/api/contract-document-uploads", form);
            Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.Created), await upload.Content.ReadAsStringAsync());
            using var receipt = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
            var uploadId = receipt.RootElement.GetProperty("id").GetGuid();
            var uploadVersion = receipt.RootElement.GetProperty("rowVersion").GetString()!;

            using var amended = await client.PutAsJsonAsync($"/api/output-contracts/{contract.Id}", new
            {
                rowVersion = Convert.ToBase64String(contract.RowVersion),
                reason = "Live appendix",
                buyerName = "Live buyer",
                signingDate = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                expiryDate = today.AddMonths(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                items = new[]
                {
                    new
                    {
                        id = item.Id, fruitTypeId = item.FruitTypeId, varietyId = item.VarietyId, unitId = item.UnitId, qualityCriteria = "Grade A",
                        requiredQuantity = 12m, agreedUnitPrice = 1m,
                        deliveryDeadline = today.AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    }
                },
                removedItemIds = Array.Empty<Guid>(),
                appendixUploadId = uploadId,
                uploadRowVersions = new Dictionary<string, string> { [uploadId.ToString("D")] = uploadVersion }
            });
            Assert.That(amended.StatusCode, Is.EqualTo(HttpStatusCode.OK), await amended.Content.ReadAsStringAsync());

            using var history = JsonDocument.Parse(await client.GetStringAsync($"/api/output-contracts/{contract.Id}/amendments"));
            var appendixId = history.RootElement.GetProperty("items")[0].GetProperty("appendixAttachmentId").GetGuid();
            using var list = JsonDocument.Parse(await client.GetStringAsync($"/api/output-contracts/{contract.Id}/attachments"));
            var listed = list.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Multiple(() =>
            {
                Assert.That(listed.GetProperty("id").GetGuid(), Is.EqualTo(appendixId));
                Assert.That(listed.GetProperty("documentKind").GetString(), Is.EqualTo("Amendment"));
            });

            using var download = await client.GetAsync($"/api/output-contracts/{contract.Id}/attachments/{appendixId}/content");
            Assert.That(download.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await download.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes), "Real Azure download must return the appendix bytes exactly.");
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
