using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class SeasonProductionSummaryIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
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
        var preview = await response.Content.ReadFromJsonAsync<SeasonProductionSummaryPreviewDto>(TestJsonOptions.CaseInsensitive);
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

        var summary = await response.Content.ReadFromJsonAsync<SeasonProductionSummaryDto>(TestJsonOptions.CaseInsensitive);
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

        Guid seasonId;
        Guid recordId;
        CropSeason cachedSeason;
        HarvestGrade cachedGrade;
        Unit cachedUnit;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "PUB_CONC_CORR");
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
            recordId = record.Id;

            cachedSeason = await db.CropSeasons.Include(cs => cs.Zone).FirstAsync(cs => cs.Id == seasonId);
            cachedGrade = grade;
            cachedUnit = unit;
        }

        using var publisherAReachedBarrier = new SemaphoreSlim(0, 1);
        using var publisherACanProceed = new SemaphoreSlim(0, 1);
        using var correctionExecuting = new SemaphoreSlim(0, 1);
        int publisherAHeld = 0;

        _factory.PublicationInterceptor.Reset();

        // Hold Publisher A before grade query, after harvest records have been materialized.
        // Distinguish Publisher A query (filtered by CropSeasonId) from the correction read (filtered by recordId)
        _factory.PublicationInterceptor.OnPublisherBeforeGradesQueryAsync = async (cmd) =>
        {
            if (cmd.CommandText.Contains("CropSeasonId", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref publisherAHeld, 1, 0) == 0)
            {
                publisherAReachedBarrier.Release();
                // Fail-safe timeout to prevent hanging test; throw explicitly on timeout
                var proceeded = await publisherACanProceed.WaitAsync(TimeSpan.FromSeconds(15));
                if (!proceeded)
                {
                    throw new TimeoutException("Publisher A timed out waiting for release signal while held at read barrier.");
                }
            }
        };

        // Intercept right before the correction UPDATE command executes on SQL Server
        _factory.PublicationInterceptor.OnCorrectionUpdateExecutingAsync = (cmd) =>
        {
            if (correctionExecuting.CurrentCount == 0)
            {
                correctionExecuting.Release();
            }
            return Task.CompletedTask;
        };

        Task<HttpResponseMessage>? publishTask = null;
        Task? correctionTask = null;

        try
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            publishTask = Task.Run(async () =>
            {
                return await client.PostAsync($"/api/crop-seasons/{seasonId}/production-summary/publish", null);
            });

            var aReached = await publisherAReachedBarrier.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.That(aReached, Is.True, "Publisher A must materialize harvest records and reach barrier within timeout.");

            Exception? correctionEx = null;

            string stepLog = "init";

            // Start correction task on an explicit transaction covering total + grades
            correctionTask = Task.Run(async () =>
            {
                try
                {
                    stepLog = "begin_scope";
                    using var editScope = _factory.Services.CreateScope();
                    var editDb = editScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                    stepLog = "begin_tx";
                    await using var correctionTx = await editDb.Database.BeginTransactionAsync();

                    stepLog = "read_record";
                    var editRecord = await editDb.HarvestRecords.Include(hr => hr.GradeQuantities).FirstAsync(hr => hr.Id == recordId);

                    stepLog = "call_correct";
                    var corrResult = editRecord.Correct(
                        cachedUnit.Id,
                        "KG",
                        1200m,
                        0m,
                        [(cachedGrade, 1200m)],
                        "Concurrent harvest auditing correction",
                        cachedSeason);

                    Assert.That(corrResult.IsSuccess, Is.True);

                    stepLog = "before_save_changes";
                    await editDb.SaveChangesAsync();

                    stepLog = "before_commit_tx";
                    await correctionTx.CommitAsync();
                    stepLog = "tx_committed";
                }
                catch (Exception ex)
                {
                    correctionEx = ex;
                }
            });

            // Assert that correction command UPDATE on HarvestRecords is actively executing against database
            var corrActive = await correctionExecuting.WaitAsync(TimeSpan.FromSeconds(15));
            var commandsDump = string.Join(" | ", _factory.PublicationInterceptor.ExecutedCommands);
            Assert.That(correctionEx, Is.Null, $"Correction task threw: {correctionEx?.Message}\n{correctionEx?.StackTrace}");
            Assert.That(corrActive, Is.True, $"Correction must execute UPDATE on HarvestRecords on an explicit transaction while Publisher A is held at the barrier. StepLog: {stepLog}. Commands: {commandsDump}");

            // Release Publisher A safely
            if (publisherACanProceed.CurrentCount == 0)
            {
                publisherACanProceed.Release();
            }

            var publishResponse = await publishTask;
            Assert.That(publishResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

            await correctionTask;

            // Verify: published snapshot has immutable TotalYield = 800m
            var summaryDto = await publishResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryDto>(TestJsonOptions.CaseInsensitive);
            Assert.That(summaryDto, Is.Not.Null);
            Assert.That(summaryDto!.TotalYield, Is.EqualTo(800m), "Published summary TotalYield must remain consistent snapshot at 800m.");
            Assert.That(summaryDto.SummaryGrades.Sum(g => g.Quantity), Is.EqualTo(800m), "Published grades sum must equal snapshot 800m.");

            // Verify: underlying harvest record has the updated 1200m
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var updatedRecord = await verifyDb.HarvestRecords.Include(hr => hr.GradeQuantities).FirstAsync(hr => hr.Id == recordId);
            Assert.That(updatedRecord.TotalHarvestedQuantity, Is.EqualTo(1200m), "Underlying harvest record must reflect correction to 1200m.");
            Assert.That(updatedRecord.GradeQuantities.Sum(g => g.Quantity), Is.EqualTo(1200m), "Underlying grades must reflect correction to 1200m.");
        }
        finally
        {
            if (publisherACanProceed.CurrentCount == 0)
            {
                publisherACanProceed.Release();
            }
            _factory.PublicationInterceptor.Reset();

            if (publishTask != null)
            {
                try
                {
                    await publishTask;
                }
                catch
                {
                    // Ignore drain exceptions on teardown
                }
            }

            if (correctionTask != null)
            {
                try
                {
                    await correctionTask;
                }
                catch
                {
                    // Ignore drain exceptions on teardown
                }
            }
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

        var summaryDto = await getResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryDto>(TestJsonOptions.CaseInsensitive);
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
        var ownerSummary = await ownerResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(ownerSummary!.TotalYield, Is.EqualTo(1200m));

        // HTX user sees published summary (200 OK)
        var htxResponse = await htxClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(htxResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var htxSummary = await htxResponse.Content.ReadFromJsonAsync<SeasonProductionSummaryDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(htxSummary!.TotalYield, Is.EqualTo(1200m));

        // Foreign owner still sees 404 CropSeason.NotFound (no private access)
        var foreignPostResponse = await foreignClient.GetAsync($"/api/crop-seasons/{seasonId}/production-summary");
        Assert.That(foreignPostResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
