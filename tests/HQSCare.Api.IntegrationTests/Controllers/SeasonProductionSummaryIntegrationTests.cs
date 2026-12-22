using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.Extensions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class SeasonProductionSummaryIntegrationTests
{
    private ObservedFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new ObservedFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private sealed class ObservedFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, static context =>
                HttpMethods.IsPost(context.Request.Method)
                && context.Request.Path.StartsWithSegments("/api/crop-seasons")
                && context.Request.Path.Value?.EndsWith("/harvests", StringComparison.Ordinal) == true));
        }
    }

    [Test]
    public async Task GetPreview_NoHarvestRecords_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, _, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PRV_NOHARV");
            seasonId = season.Id;
        }

        var response = await _client.GetAsync($"/api/crop-seasons/{seasonId}/production-summary/preview");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(SeasonProductionSummaryErrors.NoHarvestRecordsCode));
    }

    [Test]
    public async Task GetPreview_WithHarvestRecords_ShouldReturn200PreviewDto()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PRV_OK");
            seasonId = season.Id;

            // Seed harvest grade and record
            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                500m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 500m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/crop-seasons/{seasonId}/production-summary/preview");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preview = await response.Content.ReadFromJsonAsync<SeasonProductionSummaryPreviewResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(preview, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(preview!.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(preview.TotalYield, Is.EqualTo(500m));
            Assert.That(preview.HarvestRecordsCount, Is.EqualTo(1));
            Assert.That(preview.SummaryGrades, Has.Count.EqualTo(1));
            Assert.That(preview.SummaryGrades[0].GradeName, Is.EqualTo("Loai 1"));
        });
    }

    [Test]
    public async Task Publish_ValidSeason_ShouldReturn201CreatedAndLocationHeader()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_OK");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                750m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 750m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(response.Headers.Location, Is.Not.Null);
        Assert.That(response.Headers.Location!.ToString(), Does.Contain($"/api/crop-seasons/{seasonId}/production-summary"));

        var summary = await response.Content.ReadFromJsonAsync<SeasonProductionSummaryResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(summary, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(summary!.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(summary.TotalYield, Is.EqualTo(750m));
            Assert.That(summary.IsPublished, Is.True);
            Assert.That(summary.SummaryGrades, Has.Count.EqualTo(1));
        });

        // Publishing again returns 409 Conflict
        var secondResponse = await _client.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
        Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await secondResponse.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(SeasonProductionSummaryErrors.AlreadyPublishedCode));
    }

    [Test]
    public async Task Publish_ConcurrentRequests_ShouldSerializeAndReturnExactlyOne201AndOne409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_CONC");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                1000m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 1000m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        using var clientA = _factory.CreateClient();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var clientB = _factory.CreateClient();
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var taskA = clientA.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
        var taskB = clientB.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);

        var responses = await Task.WhenAll(taskA, taskB);

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "One concurrent request must succeed with 201 Created.");
        Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The concurrent request must fail with 409 Conflict.");
    }

    [Test]
    public async Task Publish_DeterministicBarrierConcurrency_ShouldSerializeAndEnforceExclusiveSnapshot()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_BARRIER");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                800m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 800m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        using var publisherAReachedBarrier = new SemaphoreSlim(0, 1);
        using var publisherACanProceed = new SemaphoreSlim(0, 1);
        using var publisherBAttemptedLock = new SemaphoreSlim(0, 1);

        _factory.PublicationInterceptor.Reset();

        // Hold Publisher A before grade query, after harvest records have been materialized
        _factory.PublicationInterceptor.OnPublisherBeforeGradesQueryAsync = async (cmd) =>
        {
            publisherAReachedBarrier.Release();
            // Fail-safe timeout to prevent hanging test; throw explicitly on timeout
            var proceeded = await publisherACanProceed.WaitAsync(TimeSpan.FromSeconds(15));
            if (!proceeded)
            {
                throw new TimeoutException("Publisher A timed out waiting for release signal while held at read barrier.");
            }
        };

        // Note: Do NOT register OnUpdLockQueryExecutingAsync here before launching Publisher A,
        // because Publisher A itself acquires the initial UPDLOCK hold query.
        // It will be registered strictly after Publisher A is confirmed at the read barrier and before launching Publisher B.

        Task<HttpResponseMessage>? taskA = null;
        Task<HttpResponseMessage>? taskB = null;

        try
        {
            using var clientA = _factory.CreateClient();
            clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var clientB = _factory.CreateClient();
            clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            taskA = Task.Run(async () =>
            {
                return await clientA.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
            });

            var aReached = await publisherAReachedBarrier.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.That(aReached, Is.True, "Publisher A must acquire lock and reach the read barrier after materializing harvest records.");

            // Register competitor lock callback strictly AFTER confirming Publisher A is at the barrier, before launching Publisher B
            _factory.PublicationInterceptor.OnUpdLockQueryExecutingAsync = (cmd) =>
            {
                if (publisherBAttemptedLock.CurrentCount == 0)
                {
                    publisherBAttemptedLock.Release();
                }
                return Task.CompletedTask;
            };

            taskB = Task.Run(async () =>
            {
                return await clientB.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
            });

            var bArrived = await publisherBAttemptedLock.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.That(bArrived, Is.True, "Publisher B must arrive at the contested UPDLOCK query while Publisher A holds transaction.");

            if (publisherACanProceed.CurrentCount == 0)
            {
                publisherACanProceed.Release();
            }

            var responses = await Task.WhenAll(taskA, taskB);

            var statusCodes = responses.Select(r => r.StatusCode).ToList();
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Exactly one concurrent request must succeed with 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The other concurrent request must be serialized and rejected with 409 Conflict.");

            var conflictResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
            var problem = await conflictResponse.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(SeasonProductionSummaryErrors.AlreadyPublishedCode));

            // Verify database state: exactly 1 root and matching children, total consistent
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var summaries = await verifyDb.SeasonProductionSummaries
                .Include(s => s.SummaryGrades)
                .Where(s => s.CropSeasonId == seasonId)
                .ToListAsync();

            Assert.That(summaries.Count, Is.EqualTo(1), "Exactly 1 root SeasonProductionSummary must be persisted.");
            var published = summaries[0];
            Assert.That(published.TotalYield, Is.EqualTo(800m));
            Assert.That(published.SummaryGrades.Count, Is.EqualTo(1));
            Assert.That(published.SummaryGrades.Sum(g => g.Quantity), Is.EqualTo(published.TotalYield), "Child grades sum must equal root TotalYield.");
        }
        finally
        {
            if (publisherACanProceed.CurrentCount == 0)
            {
                publisherACanProceed.Release();
            }
            _factory.PublicationInterceptor.Reset();

            if (taskA != null)
            {
                try
                {
                    await taskA;
                }
                catch
                {
                    // Ignore drain exceptions on teardown
                }
            }

            if (taskB != null)
            {
                try
                {
                    await taskB;
                }
                catch
                {
                    // Ignore drain exceptions on teardown
                }
            }
        }
    }

    [Test]
    public async Task Publish_ConcurrentHarvestCorrection_ShouldMaintainConsistentSnapshotAndAllowSubsequentCorrection()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var recordId = await CreateHarvestForTransactionTestAsync(seeded);

        var publishUrl = $"/api/crop-seasons/{seeded.SeasonId}/production-summary/publish";
        var harvestUrl = HarvestRecordTestData.HarvestUrl(seeded.SeasonId, recordId);
        await using var observedFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IInterceptor>(sp => new PublishCorrectionSqlObserver(
                sp.GetRequiredService<IHttpContextAccessor>(), publishUrl, harvestUrl))));
        using var publisherClient = observedFactory.CreateClient();
        using var correctionClient = observedFactory.CreateClient();
        publisherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        correctionClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        publisherClient.Timeout = TimeSpan.FromSeconds(45);
        correctionClient.Timeout = TimeSpan.FromSeconds(45);
        var observer = observedFactory.Services.GetServices<IInterceptor>().OfType<PublishCorrectionSqlObserver>().Single();

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CurrentContext.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var ct = deadline.Token;
        var initialRecord = await correctionClient.GetFromJsonAsync<HarvestRecordResponse>(harvestUrl, HarvestRecordTestData.JsonOptions, ct);
        Assert.That(initialRecord, Is.Not.Null);
        var originalRowVersion = initialRecord!.RowVersion;
        Assert.That(originalRowVersion, Has.Length.EqualTo(8));

        var correctionBody = new
        {
            measurementUnitId = seeded.KgUnitId,
            enteredQuantity = 1200m,
            estimatedDiscardedQuantityKg = 0m,
            gradeQuantities = new[] { new { harvestGradeId = seeded.GradeAId, quantityKg = 1200m } },
            correctionReason = "Concurrent harvest auditing correction",
            rowVersion = originalRowVersion,
        };

        // Release the SQL barrier on coordination timeout and let both HTTP requests drain on their own timeout.
        var publishTask = publisherClient.PostAsync(publishUrl, null);
        Task<HttpResponseMessage>? correctionTask = null;
        try
        {
            if (await Task.WhenAny(observer.PublisherAtGrades.Task, publishTask).WaitAsync(ct) == publishTask)
            {
                await WriteHttpOutcomeAsync("publish", await publishTask, ct);
                Assert.Fail("Publish returned before reaching the grade read barrier.");
            }

            var publisher = await observer.PublisherAtGrades.Task.WaitAsync(ct);
            await TestContext.Out.WriteLineAsync($"Publish grade read SQL session {publisher.SessionId}, isolation {publisher.Isolation}, trace {publisher.TraceId}");
            Assert.That(publisher.Isolation, Is.EqualTo(IsolationLevel.Serializable));

            correctionTask = correctionClient.PutAsJsonAsync(harvestUrl, correctionBody, HarvestRecordTestData.JsonOptions);
            if (await Task.WhenAny(observer.CorrectionBeforeLockWait.Task, correctionTask).WaitAsync(ct) == correctionTask)
            {
                await WriteHttpOutcomeAsync("correct", await correctionTask, ct);
                Assert.Fail("Correction returned before reaching the SQL lock observation point.");
            }

            var correction = await observer.CorrectionBeforeLockWait.Task.WaitAsync(ct);
            await TestContext.Out.WriteLineAsync($"Correction SQL session {correction.SessionId}, isolation {correction.Isolation}, trace {correction.TraceId}");
            Assert.That(correction.SessionId, Is.Not.EqualTo(publisher.SessionId));
            Assert.That(correction.Isolation, Is.EqualTo(IsolationLevel.ReadCommitted));
            using var monitorScope = _factory.Services.CreateScope();
            var monitor = monitorScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var waitType = await ObserveCorrectionLockWaitAsync(monitor, publisher.SessionId, correction.SessionId, correctionTask, ct);
            await TestContext.Out.WriteLineAsync($"SQL wait before releasing publish: {waitType ?? "unobserved"}");
            observer.ResumePublisher.TrySetResult();

            var responses = await Task.WhenAll(publishTask, correctionTask).WaitAsync(ct);
            await WriteHttpOutcomeAsync("publish", responses[0], ct);
            await WriteHttpOutcomeAsync("correct", responses[1], ct);
            var summaryDto = responses[0].StatusCode == HttpStatusCode.Created
                ? await responses[0].Content.ReadFromJsonAsync<SeasonProductionSummaryResponse>(TestJsonOptions.CaseInsensitive, ct)
                : null;
            var updatedRecord = responses[1].StatusCode == HttpStatusCode.OK
                ? await correctionClient.GetFromJsonAsync<HarvestRecordResponse>(harvestUrl, HarvestRecordTestData.JsonOptions, ct)
                : null;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(waitType, Is.Not.Null, "SQL Server must observe correction blocked by the publisher before the barrier is released.");
                Assert.That(responses[0].StatusCode, Is.EqualTo(HttpStatusCode.Created));
                Assert.That(responses[1].StatusCode, Is.EqualTo(HttpStatusCode.OK));

                if (responses[0].StatusCode == HttpStatusCode.Created)
                {
                    Assert.That(summaryDto?.TotalYield, Is.EqualTo(800m));
                    Assert.That(summaryDto?.SummaryGrades.Sum(g => g.Quantity), Is.EqualTo(800m));
                }

                if (responses[1].StatusCode == HttpStatusCode.OK)
                {
                    Assert.That(updatedRecord?.TotalHarvestedQuantityKg, Is.EqualTo(1200m));
                    Assert.That(updatedRecord?.GradeQuantities.Sum(g => g.QuantityKg), Is.EqualTo(1200m));
                    Assert.That(updatedRecord?.RowVersion, Has.Length.EqualTo(8));
                    Assert.That(updatedRecord?.RowVersion, Is.Not.EqualTo(originalRowVersion));
                }
            }
        }
        finally
        {
            observer.ResumePublisher.TrySetResult();
            try
            {
                await Task.WhenAll(publishTask, correctionTask ?? Task.CompletedTask);
            }
            catch
            {
                // Preserve the original failure if a request fails during cleanup.
            }

            using var publishResponse = publishTask.IsCompletedSuccessfully ? await publishTask : null;
            using var correctionResponse = correctionTask is { IsCompletedSuccessfully: true } ? await correctionTask : null;

            foreach (var failure in observer.SqlFailures)
            {
                await TestContext.Out.WriteLineAsync(failure);
            }
        }
    }

    [Test]
    public async Task SaveChanges_MultipleUnrelatedHarvestUpdates_CommitsBoth()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var firstId = await CreateHarvestForTransactionTestAsync(seeded);
        var secondId = await CreateHarvestForTransactionTestAsync(seeded);
        var ct = TestContext.CurrentContext.CancellationToken;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var records = await db.HarvestRecords.Where(r => r.Id == firstId || r.Id == secondId).ToListAsync(ct);
        Assert.That(records, Has.Count.EqualTo(2));
        foreach (var record in records)
        {
            record.SetPhiAssessment(true, "Reviewed warning");
        }

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var result = await unitOfWork.SaveChangesAsync(ct);
        Assert.That(result.IsSuccess, Is.True);
        var savedCount = await db.HarvestRecords.AsNoTracking().CountAsync(
            r => (r.Id == firstId || r.Id == secondId) && r.HasPhiWarning, ct);
        Assert.That(savedCount, Is.EqualTo(2));
    }

    [Test]
    public async Task SaveChanges_CorrectionsInCallerTransaction_PreservePriorWritesOnStaleVersion()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var recordId = await CreateHarvestForTransactionTestAsync(seeded);
        var ct = TestContext.CurrentContext.CancellationToken;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IHarvestRecordRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var originalRowVersion = await db.HarvestRecords.Where(r => r.Id == recordId).Select(r => r.RowVersion).SingleAsync(ct);
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seeded.SeasonId, ct);
        var grade = await db.HarvestGrades.SingleAsync(g => g.Id == seeded.GradeAId, ct);

        async Task TrackCorrectionAsync(decimal quantity)
        {
            var record = await repository.GetForCorrectionAsync(recordId, originalRowVersion, ct);
            Assert.That(record, Is.Not.Null);
            var correction = record!.Correct(seeded.KgUnitId, "KG", quantity, 0m, [(grade, quantity)], "Audited harvest", season);
            Assert.That(correction.IsSuccess, Is.True);
            repository.TrackCorrection(record, []);
        }

        await TrackCorrectionAsync(1200m);
        var firstSave = await unitOfWork.SaveChangesAsync(ct);
        Assert.That(firstSave.IsSuccess, Is.True);
        Assert.That(db.Database.CurrentTransaction, Is.SameAs(transaction));
        db.ChangeTracker.Clear();

        await TrackCorrectionAsync(1600m);
        var staleSave = await unitOfWork.SaveChangesAsync(ct);
        Assert.That(staleSave.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(db.Database.CurrentTransaction, Is.SameAs(transaction));

        async Task AssertQuantitiesAsync(decimal expected)
        {
            var record = await db.HarvestRecords.AsNoTracking().Include(r => r.GradeQuantities).SingleAsync(r => r.Id == recordId, ct);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(expected));
                Assert.That(record.GradeQuantities.Single().Quantity, Is.EqualTo(expected));
            }
        }

        await AssertQuantitiesAsync(1200m);
        await transaction.RollbackAsync(ct);
        await AssertQuantitiesAsync(800m);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Publish_InCallerSerializableTransaction_CallerRetainsOwnership(bool completePublication)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var recordId = await CreateHarvestForTransactionTestAsync(seeded);
        var ct = TestContext.CurrentContext.CancellationToken;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = scope.ServiceProvider.GetRequiredService<IPublicationTransactionManager>();
        var publisher = scope.ServiceProvider.GetRequiredService<ISeasonProductionSummaryPublisher>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var harvest = await db.HarvestRecords.SingleAsync(r => r.Id == recordId, ct);
        harvest.SetPhiAssessment(true, "Caller work preceding publication");
        var callerSave = await unitOfWork.SaveChangesAsync(ct);
        Assert.That(callerSave.IsSuccess, Is.True);

        await using (var publication = await manager.BeginPublicationScopeAsync(seeded.SeasonId, ct))
        {
            var published = await publisher.PublishAsync(seeded.SeasonId, ownerId, ct);
            Assert.That(published.IsSuccess, Is.True);
            var save = await unitOfWork.SaveChangesAsync(ct);
            Assert.That(save.IsSuccess, Is.True);
            if (completePublication)
            {
                await publication.CommitAsync(ct);
            }
            else
            {
                await publication.RollbackAsync(ct);
            }
        }

        Assert.That(db.Database.CurrentTransaction, Is.SameAs(transaction));
        var summaryExists = await db.SeasonProductionSummaries.AnyAsync(s => s.CropSeasonId == seeded.SeasonId, ct);
        var callerWriteExists = await db.HarvestRecords.AnyAsync(r => r.Id == recordId && r.HasPhiWarning, ct);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(summaryExists, Is.EqualTo(completePublication));
            Assert.That(callerWriteExists, Is.True);
        }

        await transaction.RollbackAsync(ct);
        Assert.That(await db.SeasonProductionSummaries.AnyAsync(s => s.CropSeasonId == seeded.SeasonId, ct), Is.False);
        Assert.That(await db.HarvestRecords.AnyAsync(r => r.Id == recordId && r.HasPhiWarning, ct), Is.False);
    }

    private async Task<Guid> CreateHarvestForTransactionTestAsync(HarvestRecordTestData.SeededHarvest seeded)
    {
        using var response = await HarvestRecordTestData.PostAsync(_client, seeded.SeasonId, HarvestRecordTestData.RecordBody(
            seeded, entered: 800m, discardedKg: 0m, lines: [new { harvestGradeId = seeded.GradeAId, quantityKg = 800m }]));
        var diagnostics = response.StatusCode != HttpStatusCode.Created
            ? await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(response)
            : null;
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), diagnostics);
        return await HarvestRecordTestData.ReadCreatedIdAsync(response);
    }

    private static async Task<string?> ObserveCorrectionLockWaitAsync(
        ApplicationDbContext monitor, int publisherSession, int correctionSession,
        Task<HttpResponseMessage> correctionTask, CancellationToken ct)
    {
        using var ticks = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        while (!correctionTask.IsCompleted)
        {
            var waitType = await monitor.Database.SqlQuery<string>($"""
                SELECT wait_type AS [Value]
                FROM sys.dm_exec_requests
                WHERE session_id = {correctionSession} AND blocking_session_id = {publisherSession}
                    AND wait_type LIKE N'LCK[_]M[_]%'
                """).FirstOrDefaultAsync(ct);
            if (waitType is not null)
            {
                return waitType;
            }

            await ticks.WaitForNextTickAsync(ct);
        }

        return null;
    }

    private static async Task WriteHttpOutcomeAsync(string operation, HttpResponseMessage response, CancellationToken ct)
    {
        var problem = response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            ? await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive, ct)
            : null;
        var traceId = problem is not null && problem.Extensions.TryGetValue("traceId", out var trace) ? trace : null;
        var errorCode = problem is not null && problem.Extensions.TryGetValue("errorCode", out var code) ? code : null;
        await TestContext.Out.WriteLineAsync($"{operation} HTTP {(int)response.StatusCode}, trace {traceId ?? "unavailable"}, error {errorCode ?? "none"}");
    }

    private sealed record RequestSqlSession(int SessionId, IsolationLevel? Isolation, string TraceId);

    private sealed class PublishCorrectionSqlObserver(
        IHttpContextAccessor httpContextAccessor, PathString publishPath, PathString correctionPath) : DbCommandInterceptor
    {
        public TaskCompletionSource<RequestSqlSession> PublisherAtGrades { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<RequestSqlSession> CorrectionBeforeLockWait { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ResumePublisher { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<string> SqlFailures { get; } = new();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var context = httpContextAccessor.HttpContext;
            // The publisher materializes harvest totals before running this separate grade query.
            if (GetOperation(context) == "publish" && command.Connection is SqlConnection connection &&
                command.CommandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[HarvestGradeQuantities]", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[CropSeasonId]", StringComparison.OrdinalIgnoreCase) &&
                PublisherAtGrades.TrySetResult(new(connection.ServerProcessId, command.Transaction?.IsolationLevel, context.GetTraceId())))
            {
                await ResumePublisher.Task.WaitAsync(cancellationToken);
            }

            ObserveCorrection(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ObserveCorrection(command);
            return ValueTask.FromResult(result);
        }

        public override Task CommandFailedAsync(
            DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            var context = httpContextAccessor.HttpContext;
            if (GetOperation(context) is { } operation && eventData.Exception is SqlException sqlException)
            {
                SqlFailures.Enqueue($"{operation} SQL error {sqlException.Number}, duration {eventData.Duration}, trace {context.GetTraceId()}");
            }

            return Task.CompletedTask;
        }

        private void ObserveCorrection(DbCommand command)
        {
            var context = httpContextAccessor.HttpContext;
            if (GetOperation(context) == "correct" && command.Connection is SqlConnection connection &&
                (command.CommandText.Contains("FROM CropSeasons WITH (UPDLOCK, HOLDLOCK)", StringComparison.OrdinalIgnoreCase) ||
                 command.CommandText.Contains("UPDATE [HarvestRecords]", StringComparison.OrdinalIgnoreCase) ||
                 command.CommandText.Contains("UPDATE [HarvestGradeQuantities]", StringComparison.OrdinalIgnoreCase)))
            {
                CorrectionBeforeLockWait.TrySetResult(new(connection.ServerProcessId, command.Transaction?.IsolationLevel, context.GetTraceId()));
            }
        }

        private string? GetOperation(HttpContext? context)
        {
            if (context is null)
            {
                return null;
            }

            var request = context.Request;
            if (HttpMethods.IsPost(request.Method) && request.Path == publishPath)
            {
                return "publish";
            }

            return HttpMethods.IsPut(request.Method) && request.Path == correctionPath ? "correct" : null;
        }
    }

    [Test]
    public async Task Publish_FailureAfterSaveChangesBeforeCommit_ShouldRollbackEntirely_ZeroResidualRecords()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_ROLLBACK");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                500m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 500m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        bool callbackReached = false;
        int rootCountInTx = -1;
        int gradeCountInTx = -1;
        Exception? captureException = null;

        // Simulate failure in transaction AFTER SaveChangesAsync has written root and children, but BEFORE CommitAsync
        _factory.PublicationInterceptor.Reset();
        _factory.PublicationInterceptor.OnTransactionCommittingAsync = async (tx) =>
        {
            callbackReached = true;
            try
            {
                if (tx.Connection != null)
                {
                    using var cmd = tx.Connection.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = "SELECT COUNT(1) FROM SeasonProductionSummaries WHERE CropSeasonId = @cid";
                    var param = cmd.CreateParameter();
                    param.ParameterName = "@cid";
                    param.Value = seasonId;
                    cmd.Parameters.Add(param);
                    rootCountInTx = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);

                    cmd.CommandText = "SELECT COUNT(1) FROM SeasonProductionSummaryGrades g INNER JOIN SeasonProductionSummaries s ON g.SeasonProductionSummaryId = s.Id WHERE s.CropSeasonId = @cid";
                    gradeCountInTx = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
                }
            }
            catch (Exception ex)
            {
                captureException = ex;
            }

            // Inject simulated failure before CommitAsync
            throw new InvalidOperationException("Simulated pipeline failure after SaveChangesAsync before CommitAsync.");
        };

        try
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await client.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);

            // Assertions outside HTTP pipeline:
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(captureException, Is.Null, $"Reading transaction counts failed with: {captureException?.Message}");
            Assert.That(callbackReached, Is.True, "TransactionCommitting callback must be reached before commit.");
            Assert.That(rootCountInTx, Is.EqualTo(1), "Root SeasonProductionSummary must exist in database inside transaction prior to commit failure.");
            Assert.That(gradeCountInTx, Is.EqualTo(1), "Child SeasonProductionSummaryGrades must exist in database inside transaction prior to commit failure.");

            // Verify atomic rollback: 0 root and 0 child records remain in database
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var rootsCount = await verifyDb.SeasonProductionSummaries.CountAsync(s => s.CropSeasonId == seasonId);
            var childrenCount = await verifyDb.SeasonProductionSummaryGrades
                .CountAsync(g => g.SeasonProductionSummary!.CropSeasonId == seasonId);

            Assert.That(rootsCount, Is.EqualTo(0), "No residual root SeasonProductionSummary should exist after rollback.");
            Assert.That(childrenCount, Is.EqualTo(0), "No residual child SeasonProductionSummaryGrades should exist after rollback.");
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }
    }

    [Test]
    public async Task Publish_SubsequentHarvestCorrectionOrGradeRename_ShouldNotAlterPublishedSnapshot()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        Guid seasonId;
        Guid gradeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_IMMUT");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Original Grade Name", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();
            gradeId = grade.Id;

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                600m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 600m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Publish the summary
        var publishResponse = await client.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
        Assert.That(publishResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Perform subsequent domain modifications:
        //    - Rename harvest grade
        //    - Add new harvest record to season
        using (var editScope = _factory.Services.CreateScope())
        {
            var editDb = editScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Rename grade
            var liveGrade = await editDb.HarvestGrades.FirstAsync(g => g.Id == gradeId);
            liveGrade.Update("Renamed Grade Special", 2, "Updated description");

            // Add new harvest record to the season (e.g. late entry)
            var liveSeason = await editDb.CropSeasons.FirstAsync(s => s.Id == seasonId);
            var liveZone = await editDb.Zones.FirstAsync(z => z.Id == liveSeason.ZoneId);
            var liveUnit = await editDb.Units.FirstAsync();
            var extraRecord = HarvestRecord.Create(
                liveSeason.Id,
                liveZone.Id,
                liveUnit.Id,
                "KG",
                DateOnly.FromDateTime(DateTime.UtcNow),
                400m,
                liveSeason,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(liveGrade, 400m)]).Value;
            editDb.HarvestRecords.Add(extraRecord);

            await editDb.SaveChangesAsync();
        }

        // 3. Query the published summary: snapshot MUST remain frozen and identical to publish-time values
        var getResponse = await client.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var summaryDto = await getResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(summaryDto, Is.Not.Null);

        // Frozen TotalYield must be 600m (NOT 1000m)
        Assert.That(summaryDto!.TotalYield, Is.EqualTo(600m), "Published snapshot TotalYield must remain strictly immutable.");

        // Frozen Grade name must be "Original Grade Name" (NOT "Renamed Grade Special")
        Assert.That(summaryDto.SummaryGrades.Count, Is.EqualTo(1));
        Assert.That(summaryDto.SummaryGrades[0].GradeName, Is.EqualTo("Original Grade Name"), "Published snapshot GradeName must remain strictly frozen at publication time.");
        Assert.That(summaryDto.SummaryGrades[0].Quantity, Is.EqualTo(600m));
    }

    [Test]
    public async Task GetPublishedSummary_OwnerAndHtx_AccessControlVerification()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (foreignOwnerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        using var ownerClient = _factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        using var htxClient = _factory.CreateClient();
        htxClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);

        using var foreignClient = _factory.CreateClient();
        foreignClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignOwnerToken);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_ACC");
            seasonId = season.Id;

            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                1200m,
                season,
                estimatedDiscardedQuantity: 0m,
                gradeBreakdowns: [(grade, 1200m)]).Value;

            db.HarvestRecords.Add(record);
            await db.SaveChangesAsync();
        }

        // Before publication:
        // HTX user sees 404 SeasonProductionSummary.NotFound
        var htxPreResponse = await htxClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(htxPreResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        // Foreign owner sees 404 CropSeason.NotFound
        var foreignPreResponse = await foreignClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(foreignPreResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        // Owner publishes season
        var pubResponse = await ownerClient.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
        Assert.That(pubResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // After publication:
        // Owner sees published summary (200 OK)
        var ownerResponse = await ownerClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(ownerResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var ownerSummary = await ownerResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(ownerSummary!.TotalYield, Is.EqualTo(1200m));

        // HTX user sees published summary (200 OK)
        var htxResponse = await htxClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(htxResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var htxSummary = await htxResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(htxSummary!.TotalYield, Is.EqualTo(1200m));

        // Foreign owner still sees 404 CropSeason.NotFound (no private access)
        var foreignPostResponse = await foreignClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(foreignPostResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
