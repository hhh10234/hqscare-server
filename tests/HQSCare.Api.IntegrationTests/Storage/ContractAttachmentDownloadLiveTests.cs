using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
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
public sealed class ContractAttachmentDownloadLiveTests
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
    public async Task UploadClaimDownload_RealAzure_ReturnsExactBytesThenContentNotFoundAfterObjectRemoval()
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_LIVE_AZURE") != "1")
        {
            Assert.Ignore("Live Azure QA requires explicit opt-in for the approved private containers.");
        }

        var prefix = $"fe02-qa/{Guid.NewGuid():N}/";
        var container = new BlobServiceClient(new Uri(ServiceUri), new AzureCliCredential()).GetBlobContainerClient(ContainerName);
        await using var factory = new LiveFactory(prefix);
        using var client = factory.CreateClient();
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var bytes = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.7\nFE02 live download {Guid.NewGuid():N}");
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "live-download.pdf");
            form.Add(new StringContent("Commercial"), "purpose");
            using var upload = await client.PostAsync("/api/contract-document-uploads", form);
            Assert.That(upload.IsSuccessStatusCode, Is.True, await upload.Content.ReadAsStringAsync());
            using var receipt = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
            var uploadId = receipt.RootElement.GetProperty("id").GetGuid();
            var version = receipt.RootElement.GetProperty("rowVersion").GetString()!;

            Guid fruitId, unitId;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var fruit = FruitType.Create("Live fruit " + Guid.NewGuid().ToString("N"));
                var unit = Unit.Create("LD-" + Guid.NewGuid().ToString("N")[..12], "Live unit " + Guid.NewGuid().ToString("N"));
                await db.AddRangeAsync(fruit, unit);
#if !NAME_KEY_DROP
                db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("LD-" + Guid.NewGuid().ToString("N")[..12]);
#endif
                await db.SaveChangesAsync();
                fruitId = fruit.Id;
                unitId = unit.Id;
            }

            var day = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(1);
            using var created = await client.PostAsJsonAsync("/api/output-contracts", new CreateOutputContractCommand
            {
                ContractCode = "LD-" + Guid.NewGuid().ToString("N")[..12],
                BuyerName = "Live buyer",
                SigningDate = day,
                ExpiryDate = day.AddMonths(1),
                Items = [new(fruitId, null, unitId, "Live quality", null, 10m, 1m, day.AddDays(1))],
                CommercialUploadIds = [uploadId],
                UploadRowVersions = new Dictionary<string, string> { [uploadId.ToString("D")] = version }
            });
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
            using var contract = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            var contractId = contract.RootElement.GetProperty("id").GetGuid();

            using var list = JsonDocument.Parse(await client.GetStringAsync($"/api/output-contracts/{contractId}/attachments"));
            var listed = list.RootElement.GetProperty("items").EnumerateArray().Single();
            var attachmentId = listed.GetProperty("id").GetGuid();
            Assert.That(listed.GetProperty("documentKind").GetString(), Is.EqualTo("Commercial"));

            using var download = await client.GetAsync($"/api/output-contracts/{contractId}/attachments/{attachmentId}/content");
            Assert.That(download.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await download.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes), "Real Azure download must return the uploaded bytes exactly.");

            string objectKey;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                objectKey = db.Set<Attachment>().Single(a => a.Id == attachmentId).FileUrl;
            }

            Assert.That(objectKey, Does.StartWith(prefix));
            await container.GetBlobClient(objectKey).DeleteIfExistsAsync();
            using var missing = await client.GetAsync($"/api/output-contracts/{contractId}/attachments/{attachmentId}/content");
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var problem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Attachment.ContentNotFound"));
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
