using System.Net;
using System.Net.Http.Headers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Storage;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Storage;

[TestFixture]
[NonParallelizable]
public sealed class StagedUploadConsistencyTests
{
    // UC-023 Step 5.1 (MSG-17): a Word file is checked by its content, not by its name.
    [Test]
    public async Task Upload_FalseWordFile_Returns400AndStoresNothing()
    {
        var storage = new ControlledStorage { OnUpload = _ => throw new InvalidOperationException("A refused file must not reach the storage.") };
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent("This is not a Word file."u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        form.Add(bytes, "file", "contract.docx");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), text);
        Assert.That(text, Does.Contain("InvalidFileContent").Or.Contain("UnsupportedFileType"));
        using var scope = factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
            .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM StagedUploads WHERE UploadedBy={actor} AND Status<>'Deleted'").SingleAsync(), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Upload_FailureOrCleanupWinner_PreservesRecoverableLedgerAndNeverDeletes(bool cleanupWins)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        storage.OnUpload = async key =>
        {
            if (!cleanupWins) { throw new IOException("The storage dependency is unavailable."); }
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting' WHERE BlobObjectKey={key} AND Status='Uploading'");
            Assert.That(changed, Is.EqualTo(1));
        };
        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent("%PDF-1.7\nConsistency"u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(bytes, "file", "consistency.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(cleanupWins ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(storage.DeleteCalls, Is.Zero, "A losing uploader must not delete an object without deletion ownership.");
        using var fresh = factory.Services.CreateScope();
        var context = fresh.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var state = await context.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
        Assert.That(state, Is.EqualTo(cleanupWins ? "Deleting" : "Uploading"));
    }

    [TestCase(false, 0, HttpStatusCode.BadRequest)]
    [TestCase(true, 0, HttpStatusCode.BadRequest)]
    [TestCase(false, 1, HttpStatusCode.RequestEntityTooLarge)]
    [TestCase(true, 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task Upload_MalformedSectionAndLargeEpilogue_PreservesEnvelopePrecedence(
        bool declareLength, int extraBytes, HttpStatusCode expectedStatus)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var envelope = new byte[10_100_000 + extraBytes];
        "--framing\r\nContent-Disposition: form-data; name=\"unknown\"\r\n\r\nx\r\n--framing--\r\n"u8.CopyTo(envelope);
        using var body = declareLength
            ? (HttpContent)new ByteArrayContent(envelope)
            : new StreamContent(new NonSeekableUploadBody(envelope));
        body.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=framing");
        Assert.That(body.Headers.ContentLength, Is.EqualTo(declareLength ? envelope.LongLength : (long?)null));
        using var response = await client.PostAsync("/api/contract-document-uploads", body);

        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var fresh = factory.Services.CreateScope();
        var context = fresh.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await context.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").ToListAsync();
        Assert.That(stored, Is.Empty);
    }

    private sealed class NonSeekableUploadBody(byte[] contents) : MemoryStream(contents, writable: false)
    {
        public override bool CanSeek => false;
    }

    [Test]
    public async Task Upload_AuditSaveFailsAfterBlobWrite_RollsBackStagedTransition()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage, failStagedAudit: true);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent("%PDF-1.7\nAudit failure"u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(bytes, "file", "audit.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(storage.DeleteCalls, Is.Zero);
        using var fresh = factory.Services.CreateScope();
        var context = fresh.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var state = await context.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
        Assert.That(state, Is.EqualTo("Uploading"));
        Assert.That(await context.ChangeHistories.CountAsync(h => h.EntityType == "StagedUpload" && h.ChangedBy == actor), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Cleanup_ExpiredStaged_TransitionsBeforeDeleteAndRetriesFailure(bool failFirstDelete)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent("%PDF-1.7\nCleanup"u8.ToArray());
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(bytes, "file", "cleanup.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3);
        var expired = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={created},ExpiresAt={expired} WHERE UploadedBy={actor}");
        storage.OnDelete = async () =>
        {
            using var other = factory.Services.CreateScope();
            var fresh = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var state = await fresh.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
            Assert.That(state, Is.EqualTo("Deleting"), "Deletion ownership must be visible outside the cleanup connection before network IO.");
            if (failFirstDelete) { throw new IOException("Injected delete failure."); }
        };
        var cleanup = scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>();
        if (failFirstDelete)
        {
            Assert.ThrowsAsync<IOException>(async () => await cleanup.CleanupExpiredAsync(CancellationToken.None));
            var state = await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
            Assert.That(state, Is.EqualTo("Deleting"));
            failFirstDelete = false;
        }
        Assert.That(await cleanup.CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync(), Is.EqualTo("Deleted"));
        Assert.That(await cleanup.CleanupExpiredAsync(CancellationToken.None), Is.Zero);
    }

    [Test]
    public async Task Cleanup_UnexpiredUpload_DoesNotDelete()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7\nNot expired"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "live.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var scope = factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>()
            .CleanupExpiredAsync(CancellationToken.None), Is.Zero);
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    [TestCase("valid")]
    [TestCase("missing")]
    [TestCase("metadata-failure")]
    [TestCase("etag-change")]
    public async Task Reconcile_Uploading_ValidatesExactObjectAndRetainsRecoverableFailures(string variant)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        storage.OnUpload = _ => throw new IOException("Injected failure after object write.");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7\nRecovery"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "recovery.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
        storage.MetadataMode = variant;
        var recovery = scope.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>();
        if (variant == "metadata-failure")
        {
            Assert.ThrowsAsync<IOException>(async () => await recovery.ReconcileAsync(id, CancellationToken.None));
        }
        else
        {
            Assert.That(await recovery.ReconcileAsync(id, CancellationToken.None), Is.EqualTo(
                variant == "valid" ? UploadReconciliationResult.Recovered : UploadReconciliationResult.Unchanged));
        }
        var expected = variant == "valid" ? "Staged" : "Uploading";
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo(expected));
        storage.MetadataMode = "valid";
        using var restart = factory.Services.CreateScope();
        Assert.That(await restart.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            Is.EqualTo(variant == "valid" ? UploadReconciliationResult.Unchanged : UploadReconciliationResult.Recovered));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(2));
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    [Test]
    public async Task Reconcile_TwoConcurrentAttempts_CommitExactlyOneTransitionAndSystemAudit()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        var bothReading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived = 0;
        storage.BeforeRead = async () =>
        {
            if (Interlocked.Increment(ref arrived) == 2) { bothReading.SetResult(); }
            await bothReading.Task.WaitAsync(TimeSpan.FromSeconds(15));
        };
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        var results = await Task.WhenAll(
            first.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            second.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None));
        Assert.That(results.Count(r => r == UploadReconciliationResult.Recovered), Is.EqualTo(1));
        await AssertRecoveredAsync(factory, storage, id);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Reconcile_LateUploader_OriginalVersionCasPreservesWinner(bool reconcilerWins)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var uploaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseUpload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        storage.OnUpload = async _ => { uploaded.SetResult(); await releaseUpload.Task.WaitAsync(TimeSpan.FromSeconds(15)); };
        using var form = RecoveryForm();
        var upload = client.PostAsync("/api/contract-document-uploads", form);
        await uploaded.Task.WaitAsync(TimeSpan.FromSeconds(15));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!reconcilerWins)
        {
            storage.BeforeRead = async () => { readStarted.SetResult(); await releaseRead.Task.WaitAsync(TimeSpan.FromSeconds(15)); };
        }
        var reconciliation = scope.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None);
        if (reconcilerWins)
        {
            Assert.That(await reconciliation, Is.EqualTo(UploadReconciliationResult.Recovered));
            releaseUpload.SetResult();
        }
        else
        {
            await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(15));
            releaseUpload.SetResult();
            var completedUpload = await upload;
            Assert.That(completedUpload.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            releaseRead.SetResult();
        }
        using var response = await upload;
        Assert.That(response.StatusCode, Is.EqualTo(reconcilerWins ? HttpStatusCode.Conflict : HttpStatusCode.Created));
        Assert.That(await reconciliation, Is.EqualTo(reconcilerWins ? UploadReconciliationResult.Recovered : UploadReconciliationResult.Unchanged));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(2));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Staged"));
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    private static MultipartFormDataContent RecoveryForm()
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7\nRecovery race"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "race.pdf");
        form.Add(new StringContent("Commercial"), "purpose");
        return form;
    }

    private static async Task<Guid> CreateInterruptedUploadAsync(StorageFactory factory, ControlledStorage storage)
    {
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        storage.OnUpload = _ => throw new IOException("Injected failure after write.");
        using var form = RecoveryForm();
        using var response = await client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
            .SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
    }

    private static async Task AssertRecoveredAsync(StorageFactory factory, ControlledStorage storage, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Staged"));
        var audit = await db.ChangeHistories.Where(h => h.EntityId == id && h.Action == "Update").SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(audit.ActorType, Is.EqualTo(HQSCare.Domain.Enums.ActorType.BackgroundJob));
            Assert.That(audit.ChangedBy, Is.Null);
            Assert.That(audit.ClientIp, Is.Null);
            Assert.That(storage.DeleteCalls, Is.Zero);
        });
    }

    [Test]
    public async Task Reconcile_AuditSaveFailure_RollsBackStateAndRestartRecovers()
    {
        var storage = new ControlledStorage();
        var fault = new RecoveryAuditFault();
        await using var factory = new StorageFactory(storage, recoveryFault: fault);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        fault.Enabled = true;
        using (var scope = factory.Services.CreateScope())
        {
            Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.ServiceProvider
                .GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None));
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Uploading"));
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(1));
        }
        fault.Enabled = false;
        using var restart = factory.Services.CreateScope();
        Assert.That(await restart.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            Is.EqualTo(UploadReconciliationResult.Recovered));
        await AssertRecoveredAsync(factory, storage, id);
    }

    [TestCase("Staged")]
    [TestCase("Deleting")]
    [TestCase("Deleted")]
    [TestCase("foreign-prefix")]
    [TestCase("expired")]
    [TestCase("future")]
    public async Task Reconcile_IneligibleRow_NeverLooksUpOrChangesObject(string variant)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (variant is "Staged" or "Deleting" or "Deleted")
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status={variant} WHERE Id={id}");
        }
        else if (variant == "foreign-prefix")
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET BlobObjectKey={'x' + Guid.NewGuid().ToString("N")} WHERE Id={id}");
        }
        else
        {
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var created = variant == "future" ? now.AddHours(1) : now.AddDays(-2);
            var expiry = variant == "future" ? now.AddDays(2) : now.AddDays(-1);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        }
        storage.MetadataMode = "metadata-failure";
        Assert.That(await scope.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            Is.EqualTo(UploadReconciliationResult.Unchanged));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(1));
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    [Test]
    public async Task Reconcile_CommitAcknowledgementFails_FreshRetryObservesCommittedState()
    {
        var storage = new ControlledStorage();
        var commitFault = new CommitAcknowledgementFault();
        await using var factory = new StorageFactory(storage, commitFault: commitFault);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        commitFault.Enabled = true;
        using (var scope = factory.Services.CreateScope())
        {
            Assert.ThrowsAsync<IOException>(async () => await scope.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>()
                .ReconcileAsync(id, CancellationToken.None));
        }
        commitFault.Enabled = false;
        await AssertRecoveredAsync(factory, storage, id);
        using var restart = factory.Services.CreateScope();
        Assert.That(await restart.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            Is.EqualTo(UploadReconciliationResult.Unchanged));
        var db = restart.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Reconcile_AttachmentLinkedOrClaimed_PreservesObjectAndHistory(bool claimed)
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var key = await db.Database.SqlQuery<string>($"SELECT BlobObjectKey AS Value FROM StagedUploads WHERE Id={id}").SingleAsync();
        var contract = HQSCare.Domain.Entities.OutputContract.Create($"T02-{Guid.NewGuid():N}", "QA buyer",
            new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1)).Value;
        db.OutputContracts.Add(contract);
        var attachment = HQSCare.Domain.Entities.Attachment.Create("OutputContract", contract.Id, HQSCare.Domain.Enums.FileType.Document,
            HQSCare.Domain.Enums.DocumentKind.ContractDocument, key, "test.pdf", "application/pdf", 10, null,
            HQSCare.Domain.Enums.ActorType.BackgroundJob, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        db.Set<HQSCare.Domain.Entities.Attachment>().Add(attachment);
        await db.SaveChangesAsync();
        if (claimed)
        {
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Claimed',AttachmentId={attachment.Id},TargetContractId={contract.Id},ClaimedAt={now} WHERE Id={id}");
        }
        storage.MetadataMode = "metadata-failure";
        Assert.That(await scope.ServiceProvider.GetRequiredService<IStagedContractUploadReconciliation>().ReconcileAsync(id, CancellationToken.None),
            Is.EqualTo(UploadReconciliationResult.Unchanged));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(),
            Is.EqualTo(claimed ? "Claimed" : "Uploading"));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(1));
        var cleanupNow = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var oldCreated = cleanupNow.AddDays(-3); var oldExpiry = cleanupNow.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={oldCreated},ExpiresAt={oldExpiry},BlobETag='stable' WHERE Id={id}");
        Assert.That(await scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.Zero);
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    [Test]
    public async Task Cleanup_TwoProcessors_OnlyOneEntersDestructiveStorageCall()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var setup = factory.Services.CreateScope();
        var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = setup.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3); var expiry = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Staged',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        var deleting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        storage.OnDelete = async () => { deleting.SetResult(); await release.Task.WaitAsync(TimeSpan.FromSeconds(15)); };
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();
        var winner = first.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None);
        await deleting.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.That(await second.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.Zero);
        Assert.That(storage.DeleteCalls, Is.EqualTo(1));
        release.SetResult();
        Assert.That(await winner, Is.EqualTo(1));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleted"));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob), Is.EqualTo(2));
    }

    [Test]
    public async Task Cleanup_MoreThanOneBatch_DrainsWithoutChangingBatchLimit()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3); var expiry = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Staged',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        for (var i = 0; i < 100; i++)
        {
            var next = Guid.NewGuid(); var suffix = Guid.NewGuid().ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StagedUploads (Id,BlobObjectKey,BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt) SELECT {next},LEFT(BlobObjectKey,LEN(BlobObjectKey)-32)+{suffix},BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt FROM StagedUploads WHERE Id={id}");
        }
        var cleanup = scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>();
        Assert.That(await cleanup.CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(100));
        Assert.That(await cleanup.CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
        Assert.That(storage.DeleteCalls, Is.EqualTo(101));
    }

    [Test]
    public async Task Cleanup_BeforeCommitAuditFailure_DoesNotDeleteAndReleasesSessionLock()
    {
        var storage = new ControlledStorage(); var fault = new RecoveryAuditFault();
        await using var factory = new StorageFactory(storage, recoveryFault: fault);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3); var expiry = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Staged',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        fault.Enabled = true;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None));
        Assert.That(storage.DeleteCalls, Is.Zero);
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Staged"));
        fault.Enabled = false;
        using var retry = factory.Services.CreateScope();
        Assert.That(await retry.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
    }

    [TestCase("commit-ack")]
    [TestCase("after-delete")]
    [TestCase("cancel")]
    public async Task Cleanup_InterruptedOwnershipOrFinalization_RestartConverges(string variant)
    {
        var storage = new ControlledStorage(); var ack = new CommitAcknowledgementFault(); var audit = new RecoveryAuditFault();
        await using var factory = new StorageFactory(storage, recoveryFault: audit, commitFault: ack);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3); var expiry = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Staged',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        using var cancellation = new CancellationTokenSource();
        if (variant == "commit-ack") { ack.Enabled = true; }
        storage.OnDelete = async () =>
        {
            if (variant == "after-delete") { audit.Enabled = true; }
            if (variant == "cancel") { await cancellation.CancelAsync(); throw new OperationCanceledException(cancellation.Token); }
        };
        try
        {
            await scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(cancellation.Token);
            Assert.Fail("The injected fault must interrupt cleanup.");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException) { }
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleting"));
        Assert.That(storage.DeleteCalls, Is.EqualTo(variant == "commit-ack" ? 0 : 1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob), Is.EqualTo(1));
        ack.Enabled = false; audit.Enabled = false; storage.OnDelete = null;
        using var restart = factory.Services.CreateScope();
        Assert.That(await restart.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleted"));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob), Is.EqualTo(2));
        // Same physical SQL pool must no longer retain this session-owned resource.
        var resource = $"StagedUploadCleanup:{id:D}";
        var lockMode = await db.Database.SqlQuery<string>($"SELECT APPLOCK_MODE('public',{resource},'Session') AS Value").SingleAsync();
        Assert.That(lockMode, Is.EqualTo("NoLock"));
    }

    [Test]
    public async Task Maintenance_MissingObjectsDoNotStarveRecoverableRow_AcrossFreshScopes()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        for (var i = 0; i < 100; i++)
        {
            var next = Guid.NewGuid(); var suffix = Guid.NewGuid().ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StagedUploads (Id,BlobObjectKey,BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt) SELECT {next},LEFT(BlobObjectKey,LEN(BlobObjectKey)-32)+{suffix},BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt FROM StagedUploads WHERE Id={id}");
        }
        storage.OnlyExistingKey = await db.Database.SqlQuery<string>($"SELECT TOP(1) BlobObjectKey AS Value FROM StagedUploads WHERE UploadedBy=(SELECT UploadedBy FROM StagedUploads WHERE Id={id}) ORDER BY Id DESC").SingleAsync();
        var first = await scope.ServiceProvider.GetRequiredService<IStagedUploadMaintenance>().RunCycleAsync(CancellationToken.None);
        Assert.That(first.Inspected, Is.EqualTo(100));
        Assert.That(first.Recovered, Is.Zero);
        using var second = factory.Services.CreateScope();
        var nextCycle = await second.ServiceProvider.GetRequiredService<IStagedUploadMaintenance>().RunCycleAsync(CancellationToken.None);
        Assert.That(nextCycle.Inspected, Is.EqualTo(1));
        Assert.That(nextCycle.Recovered, Is.EqualTo(1));
        Assert.That(storage.DeleteCalls, Is.Zero);
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE BlobObjectKey={storage.OnlyExistingKey}").SingleAsync(), Is.EqualTo("Staged"));
    }

    [Test]
    public async Task Worker_Restart_RecoversPendingDeletingLedger()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var created = now.AddDays(-3); var expiry = now.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContractStorage:MaintenanceEnabled"] = "true", ["ContractStorage:MaintenanceIntervalSeconds"] = "1"
        }).Build();
        var type = typeof(HQSCare.Infrastructure.AssemblyMarker).Assembly.GetType("HQSCare.Infrastructure.Storage.StagedUploadMaintenanceWorker", true)!;
        using var first = (Microsoft.Extensions.Hosting.BackgroundService)ActivatorUtilities.CreateInstance(factory.Services, type, configuration);
        storage.OnDelete = () => throw new IOException("Injected failed cycle before restart.");
        await first.StartAsync(CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (storage.DeleteCalls == 0) { await Task.Yield(); deadline.Token.ThrowIfCancellationRequested(); }
        await first.StopAsync(deadline.Token);
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleting"));
        storage.OnDelete = null;
        using var restarted = (Microsoft.Extensions.Hosting.BackgroundService)ActivatorUtilities.CreateInstance(factory.Services, type, configuration);
        await restarted.StartAsync(CancellationToken.None);
        try
        {
            while (await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync() != "Deleted")
            {
                deadline.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }
        finally { await restarted.StopAsync(CancellationToken.None); }
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob), Is.EqualTo(1));
    }

    [Test]
    public async Task Cleanup_CanceledDelete_ReusesSamePhysicalPoolSessionWithoutLock()
    {
        var storage = new ControlledStorage();
        var pool = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(CustomWebApplicationFactory.GetIntegrationConnectionString())
        { ApplicationName = "T03Pool-" + Guid.NewGuid().ToString("N"), MaxPoolSize = 1 };
        await using var factory = new StorageFactory(storage, isolatedConnection: pool.ConnectionString);
        var id = await CreateInterruptedUploadAsync(factory, storage);
        int originalSession;
        using (var setup = factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var now = setup.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var created = now.AddDays(-3); var expiry = now.AddDays(-2);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Staged',BlobETag='stable',CreatedAt={created},ExpiresAt={expiry} WHERE Id={id}");
            using var cancellation = new CancellationTokenSource();
            storage.OnDelete = async () => { await cancellation.CancelAsync(); throw new OperationCanceledException(cancellation.Token); };
            await db.Database.OpenConnectionAsync();
            originalSession = await db.Database.SqlQueryRaw<int>("SELECT CONVERT(int,@@SPID) AS Value").SingleAsync();
            Assert.ThrowsAsync<OperationCanceledException>(async () => await setup.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(cancellation.Token));
            var resource = $"StagedUploadCleanup:{id:D}";
            Assert.That(await db.Database.SqlQuery<string>($"SELECT APPLOCK_MODE('public',{resource},'Session') AS Value").SingleAsync(), Is.EqualTo("NoLock"));
            await db.Database.CloseConnectionAsync();
        }
        storage.OnDelete = null;
        using var retry = factory.Services.CreateScope();
        var fresh = retry.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await fresh.Database.OpenConnectionAsync();
        Assert.That(await fresh.Database.SqlQueryRaw<int>("SELECT CONVERT(int,@@SPID) AS Value").SingleAsync(), Is.EqualTo(originalSession));
        Assert.That(await retry.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.EqualTo(1));
        Assert.That(await fresh.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleted"));
        await fresh.Database.CloseConnectionAsync();
        Microsoft.Data.SqlClient.SqlConnection.ClearPool((Microsoft.Data.SqlClient.SqlConnection)fresh.Database.GetDbConnection());
    }

    [Test]
    public async Task Cleanup_DuringActiveUpload_PreservesObjectAndLateUploaderCannotUndoDeleting()
    {
        var storage = new ControlledStorage();
        await using var factory = new StorageFactory(storage);
        using var client = factory.CreateClient();
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        storage.OnUpload = async _ => { written.SetResult(); await release.Task.WaitAsync(TimeSpan.FromSeconds(15)); };
        using var form = RecoveryForm();
        var upload = client.PostAsync("/api/contract-document-uploads", form);
        await written.Task.WaitAsync(TimeSpan.FromSeconds(15));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = await db.Database.SqlQuery<Guid>($"SELECT Id AS Value FROM StagedUploads WHERE UploadedBy={actor}").SingleAsync();
        Assert.That(await scope.ServiceProvider.GetRequiredService<IStagedContractUploadCleanup>().CleanupExpiredAsync(CancellationToken.None), Is.Zero);
        Assert.That(storage.DeleteCalls, Is.Zero);
        // Controlled ledger fixture exercises the already-approved Uploading→Deleting branch, not a business claim.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting' WHERE Id={id} AND Status='Uploading'");
        release.SetResult();
        using var response = await upload;
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Deleting"));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(1));
        Assert.That(storage.DeleteCalls, Is.Zero);
    }

    private sealed class CommitAcknowledgementFault : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
    {
        public bool Enabled { get; set; }
        public override Task TransactionCommittedAsync(System.Data.Common.DbTransaction transaction,
            Microsoft.EntityFrameworkCore.Diagnostics.TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (Enabled) { throw new IOException("Injected lost acknowledgement after actual SQL commit."); }
            return Task.CompletedTask;
        }
    }

    private sealed class RecoveryAuditFault : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context?.ChangeTracker.Entries<HQSCare.Domain.Entities.ChangeHistory>().Any(e =>
                e.State == EntityState.Added && e.Entity.ActorType == HQSCare.Domain.Enums.ActorType.BackgroundJob && e.Entity.EntityType == "StagedUpload") == true)
            {
                throw new InvalidOperationException("Injected recovery audit failure.");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailStagedAuditInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<HQSCare.Domain.Entities.ChangeHistory>()
                .Any(e => e.State == EntityState.Added && e.Entity.EntityType == "StagedUpload" && e.Entity.Action == "Update") == true)
            {
                throw new InvalidOperationException("Injected staged audit persistence failure.");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class StorageFactory(ControlledStorage storage, bool failStagedAudit = false, RecoveryAuditFault? recoveryFault = null, CommitAcknowledgementFault? commitFault = null, string? isolatedConnection = null) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            if (isolatedConnection is not null) { builder.UseSetting("ConnectionStrings:DefaultConnection", isolatedConnection); }
            builder.UseSetting("ContractStorage:ServiceUri", "https://hqscarestorage2026.blob.core.windows.net/");
            builder.UseSetting("ContractStorage:Container", "hqscare-qa-staging");
            builder.UseSetting("ContractStorage:OwnedPrefix", $"fe02-qa/{Guid.NewGuid():N}/");
            builder.UseSetting("ContractStorage:CredentialMode", "AzureCli");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IContractFileStorage>();
                services.AddSingleton<IContractFileStorage>(storage);
                services.RemoveAll<IContractFileInventory>();
                services.AddSingleton<IContractFileInventory>(storage);
                services.RemoveAll<IContractFileMetadataReader>();
                services.AddSingleton<IContractFileMetadataReader>(storage);
                if (commitFault is not null)
                {
                    services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(commitFault);
                }
                if (recoveryFault is not null)
                {
                    services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(recoveryFault);
                }
                if (failStagedAudit)
                {
                    services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(new FailStagedAuditInterceptor());
                }
            });
        }
    }

    private sealed class ControlledStorage : IContractFileStorage, IContractFileMetadataReader, IContractFileInventory
    {
        public Func<string, Task>? OnUpload { get; set; }
        public int DeleteCalls { get; private set; }
        public Func<Task>? OnDelete { get; set; }
        public string MetadataMode { get; set; } = "valid";
        public string? OnlyExistingKey { get; set; }
        public Task<ContractFileInventoryPage> ReadOwnedPageAsync(string? continuationToken, CancellationToken ct) =>
            Task.FromResult(new ContractFileInventoryPage([], null));
        public Func<Task>? BeforeRead { get; set; }
        private byte[] _content = [];
        private string _contentType = string.Empty;
        private int _metadataCalls;

        public Task<ContractFileMetadata?> GetMetadataAsync(string objectKey, CancellationToken ct)
        {
            _metadataCalls++;
            if (MetadataMode == "metadata-failure") { throw new IOException("Injected metadata failure."); }
            return Task.FromResult<ContractFileMetadata?>(MetadataMode == "missing" || OnlyExistingKey is not null && objectKey != OnlyExistingKey ? null :
                new ContractFileMetadata(objectKey, MetadataMode == "etag-change" && _metadataCalls % 2 == 0 ? "\"changed\"" : "\"stable\"", _content.Length, _contentType));
        }

        public async Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
        {
            using var bytes = new MemoryStream();
            await content.CopyToAsync(bytes, ct);
            _content = bytes.ToArray();
            _contentType = contentType;
            if (OnUpload is not null) { await OnUpload(objectKey); }
            return new StoredContractFile(objectKey, "\"stable\"", content.Length);
        }

        public async Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct)
        {
            if (BeforeRead is not null) { await BeforeRead(); }
            return new ContractFileRead(new MemoryStream(_content, false), _content.Length, _contentType);
        }

        public async Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct)
        {
            DeleteCalls++;
            if (OnDelete is not null) { await OnDelete(); }
        }
    }
}
