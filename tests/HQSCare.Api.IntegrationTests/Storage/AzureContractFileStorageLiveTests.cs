using System.Text;
using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using HQSCare.Infrastructure.Storage;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Storage;

[TestFixture]
[NonParallelizable]
[Category("LiveAzure")]
public class AzureContractFileStorageLiveTests
{
    [TestCase("hqscare-qa-staging")]
    [TestCase("hqscare-qa-attachments")]
    public async Task AzureCli_UniqueOwnedBlob_RoundTripsAndConditionalCleanup(string containerName)
    {
        if (Environment.GetEnvironmentVariable("HQSCARE_RUN_LIVE_AZURE") != "1")
        {
            Assert.Ignore("Live Azure QA requires explicit opt-in for the approved private containers.");
        }
        var service = new BlobServiceClient(new Uri("https://hqscarestorage2026.blob.core.windows.net/"), new AzureCliCredential());
        var container = service.GetBlobContainerClient(containerName);
        var access = await container.GetAccessPolicyAsync();
        Assert.That(access.Value.BlobPublicAccess, Is.EqualTo(Azure.Storage.Blobs.Models.PublicAccessType.None));
        var prefix = $"fe02-qa/{Guid.NewGuid():N}/";
        var key = prefix + "smoke.txt";
        var storage = new AzureContractFileStorage(container, prefix);
        var bytes = Encoding.UTF8.GetBytes("FE02 private Azure QA byte round-trip.");
        string? etag = null;
        try
        {
            await using var input = new MemoryStream(bytes);
            var uploaded = await storage.UploadAsync(key, input, "text/plain", CancellationToken.None);
            etag = uploaded.ETag;
            Assert.That(uploaded.Length, Is.EqualTo(bytes.Length));
            await using var download = await storage.OpenReadAsync(key, CancellationToken.None);
            Assert.That(download, Is.Not.Null);
            using var buffer = new MemoryStream();
            await download!.Content.CopyToAsync(buffer);
            Assert.That(buffer.ToArray(), Is.EqualTo(bytes));
            await using var duplicate = new MemoryStream(bytes);
            var overwrite = Assert.ThrowsAsync<RequestFailedException>(() => storage.UploadAsync(key, duplicate, "text/plain", CancellationToken.None));
            Assert.That(overwrite!.Status, Is.AnyOf(409, 412));
            var wrongDelete = Assert.ThrowsAsync<RequestFailedException>(() => storage.DeleteAsync(key, "\"wrong-etag\"", CancellationToken.None));
            Assert.That(wrongDelete!.Status, Is.EqualTo(412));
        }
        finally
        {
            if (etag is not null) { await storage.DeleteAsync(key, etag, CancellationToken.None); }
        }
        Assert.That(await storage.OpenReadAsync(key, CancellationToken.None), Is.Null);
    }
}
