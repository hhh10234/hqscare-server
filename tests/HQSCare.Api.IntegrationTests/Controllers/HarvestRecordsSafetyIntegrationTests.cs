using System.Net;
using System.Text.Json;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestRecordsSafetyIntegrationTests
{
    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    private TimeProvider Clock => _factory.Services.GetRequiredService<TimeProvider>();

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }

        _disposables.Clear();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _factory.DisposeAsync();
    }

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var rawJson = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });
        return doc;
    }

    [Test]
    public async Task Correct_StaleRowVersion_Returns409AndKeepsFirstCorrection()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var createBody = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m, lines:
        [
            new { harvestGradeId = s.GradeAId, quantityKg = 300m },
            new { harvestGradeId = s.GradeBId, quantityKg = 180m }
        ]);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, createBody);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));
        var rv1 = Convert.ToBase64String(initialDto.RowVersion);

        var put1Body = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 310m },
                new { harvestGradeId = s.GradeBId, quantityKg = 170m }
            },
            correctionReason = "First",
            rowVersion = rv1
        };

        using var put1Res = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, put1Body);
        Assert.That(put1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var winningDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));
        Assert.That(winningDto.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));

        var put2Body = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 320m },
                new { harvestGradeId = s.GradeBId, quantityKg = 160m }
            },
            correctionReason = "Second",
            rowVersion = rv1
        };

        using var put2Res = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, put2Body);
        using var doc = await AssertProblemAsync(put2Res, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            var lineA = record!.GradeQuantities.First(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA.Quantity, Is.EqualTo(310m));
            Assert.That(record.CorrectionReason, Is.EqualTo("First"));
            Assert.That(record.RowVersion, Is.EqualTo(winningDto.RowVersion));

            Assert.That(history, Has.Count.EqualTo(2));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[1].Action, Is.EqualTo("Update"));
            Assert.That(history[1].Reason, Is.EqualTo("First"));
            using var auditSnapshot = JsonDocument.Parse(history[1].NewValues!);
            var auditGradeQuantities = auditSnapshot.RootElement.GetProperty("GradeQuantities")
                .EnumerateArray()
                .Select(line => (line.GetProperty("HarvestGradeId").GetGuid(), line.GetProperty("Quantity").GetDecimal()))
                .ToArray();
            Assert.That(auditGradeQuantities, Is.EquivalentTo(((Guid, decimal)[])[(s.GradeAId, 310m), (s.GradeBId, 170m)]));
        });
    }

    [Test]
    public async Task Correct_GradeOnlyChangesFromSameRowVersion_SecondReturns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var createBody = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m, lines:
        [
            new { harvestGradeId = s.GradeAId, quantityKg = 300m },
            new { harvestGradeId = s.GradeBId, quantityKg = 180m }
        ]);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, createBody);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var put0Body = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 310m },
                new { harvestGradeId = s.GradeBId, quantityKg = 150m }
            },
            correctionReason = "Same reason",
            rowVersion = initialDto.RowVersion
        };
        using var put0Res = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, put0Body);
        Assert.That(put0Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));
        var rv2 = Convert.ToBase64String(dto2.RowVersion);

        var put1Body = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 320m },
                new { harvestGradeId = s.GradeBId, quantityKg = 150m }
            },
            correctionReason = "Same reason",
            rowVersion = rv2
        };
        using var put1Res = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, put1Body);
        Assert.That(put1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var put2Body = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 330m },
                new { harvestGradeId = s.GradeBId, quantityKg = 150m }
            },
            correctionReason = "Same reason",
            rowVersion = rv2
        };
        using var put2Res = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, put2Body);
        using var doc = await AssertProblemAsync(put2Res, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // proves that a correction changing only grade lines still bumps and checks the root row version (D10)
        var (record, _) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            var lineA = record!.GradeQuantities.First(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA.Quantity, Is.EqualTo(320m));
        });

        var dtoAfterPut1 = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));
        var rvAfterPut1 = Convert.ToBase64String(dtoAfterPut1.RowVersion);
        Assert.That(rvAfterPut1, Is.Not.EqualTo(rv2));
    }

    [Test]
    public async Task Correct_AddAndRemoveLines_LeavesNoOrphanRows()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var createBody = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m, lines:
        [
            new { harvestGradeId = s.GradeAId, quantityKg = 300m },
            new { harvestGradeId = s.GradeBId, quantityKg = 180m }
        ]);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, createBody);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var gradeCId = await HarvestRecordTestData.SeedGradeAsync(_factory, s.OrchardId, s.VarietyId, "Grade C", 3);

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = gradeCId, quantityKg = 100m }
            },
            correctionReason = "Add C Remove B",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var gradeLines = await db.HarvestGradeQuantities
            .AsNoTracking()
            .Where(q => q.HarvestRecordId == id)
            .OrderBy(q => q.HarvestGradeId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(gradeLines, Has.Count.EqualTo(2));
            Assert.That(gradeLines.Select(l => l.HarvestGradeId), Is.EquivalentTo((Guid[])[s.GradeAId, gradeCId]));

            var hasGradeB = gradeLines.Any(l => l.HarvestGradeId == s.GradeBId);
            Assert.That(hasGradeB, Is.False, "Grade B line must be removed from HarvestGradeQuantities.");
        });

        var directGradeBCount = await db.HarvestGradeQuantities
            .AsNoTracking()
            .CountAsync(q => q.HarvestRecordId == id && q.HarvestGradeId == s.GradeBId);
        Assert.That(directGradeBCount, Is.EqualTo(0));

        var directTotalCount = await db.HarvestGradeQuantities
            .AsNoTracking()
            .CountAsync(q => q.HarvestRecordId == id);
        Assert.That(directTotalCount, Is.EqualTo(2));
    }

    [Test]
    [NonParallelizable]
    public async Task Correct_PreCommitFault_RollsBackRecordAndAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var createBody = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m, lines:
        [
            new { harvestGradeId = s.GradeAId, quantityKg = 300m },
            new { harvestGradeId = s.GradeBId, quantityKg = 180m }
        ]);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, createBody);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        _factory.PublicationInterceptor.Reset();

        var recordSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                recordSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("HarvestRecords", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("UPDATE", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (recordSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit fault during harvest correction.");
            }

            return Task.CompletedTask;
        };

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 310m },
                new { harvestGradeId = s.GradeBId, quantityKg = 170m }
            },
            correctionReason = "Fault",
            rowVersion = initialDto.RowVersion
        };

        try
        {
            using var putResponse = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
            using var doc = await AssertProblemAsync(putResponse, HttpStatusCode.InternalServerError, ApiErrorCodes.UnexpectedError);

            Assert.Multiple(() =>
            {
                Assert.That(recordSqlWriteObserved, Is.True, "HarvestRecords SQL UPDATE command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);
            Assert.Multiple(() =>
            {
                Assert.That(record, Is.Not.Null);
                var lineA = record!.GradeQuantities.First(g => g.HarvestGradeId == s.GradeAId);
                Assert.That(lineA.Quantity, Is.EqualTo(300m));
                Assert.That(record.CorrectionReason, Is.Null);
                Assert.That(history, Has.Count.EqualTo(1));
                Assert.That(history[0].Action, Is.EqualTo("Create"));
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }

        var currentDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));
        var retryPutBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 310m },
                new { harvestGradeId = s.GradeBId, quantityKg = 170m }
            },
            correctionReason = "Fault retry",
            rowVersion = currentDto.RowVersion
        };

        using var retryResponse = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, retryPutBody);
        Assert.That(retryResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (finalRecord, finalHistory) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(finalRecord, Is.Not.Null);
            var lineA = finalRecord!.GradeQuantities.First(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA.Quantity, Is.EqualTo(310m));
            Assert.That(finalRecord.CorrectionReason, Is.EqualTo("Fault retry"));
            Assert.That(finalHistory, Has.Count.EqualTo(2));
        });
    }

    [Test]
    [NonParallelizable]
    public async Task Create_PreCommitFault_RollsBackRecordAndAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        _factory.PublicationInterceptor.Reset();

        var recordSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                recordSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("HarvestRecords", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (recordSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit fault during harvest creation.");
            }

            return Task.CompletedTask;
        };

        var body = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m, lines:
        [
            new { harvestGradeId = s.GradeAId, quantityKg = 300m },
            new { harvestGradeId = s.GradeBId, quantityKg = 180m }
        ]);

        try
        {
            using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
            using var doc = await AssertProblemAsync(response, HttpStatusCode.InternalServerError, ApiErrorCodes.UnexpectedError);

            Assert.Multiple(() =>
            {
                Assert.That(recordSqlWriteObserved, Is.True, "HarvestRecords SQL INSERT command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            var (records, gradeLines, histories) = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
            Assert.Multiple(() =>
            {
                Assert.That(records, Is.EqualTo(0), "No HarvestRecords must be written after rollback.");
                Assert.That(gradeLines, Is.EqualTo(0), "No HarvestGradeQuantities must be written after rollback.");
                Assert.That(histories, Is.EqualTo(0), "No ChangeHistories must be written after rollback.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }

        using var retryResponse = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(retryResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var (finalRecords, finalGradeLines, finalHistories) = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(finalRecords, Is.EqualTo(1));
            Assert.That(finalGradeLines, Is.EqualTo(2));
            Assert.That(finalHistories, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Audit_UsesServerClockActorAndClientIp()
    {
        const string expectedIp = "203.0.113.79";
        var (initialClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IClientIpProvider>();
                services.AddScoped<IClientIpProvider>(_ => new FixedClientIpProvider(expectedIp));
            });
        });

        using var testClient = customFactory.CreateClient();
        testClient.DefaultRequestHeaders.Authorization = initialClient.DefaultRequestHeaders.Authorization;

        var fakeUserId = Guid.NewGuid();
        var fakeChangedBy = Guid.NewGuid();
        var fakeOwnerId = Guid.NewGuid();
        var fakeZoneId = Guid.NewGuid();

        var postBody = new
        {
            harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1),
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            userId = fakeUserId,
            changedBy = fakeChangedBy,
            ownerId = fakeOwnerId,
            zoneId = fakeZoneId,
            changedAt = "2000-01-01T00:00:00Z"
        };

        var beforePost = Clock.GetUtcNow();
        using var postResponse = await HarvestRecordTestData.PostAsync(testClient, s.SeasonId, postBody);
        var afterPost = Clock.GetUtcNow();

        Assert.That(postResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var postResponseStr = await postResponse.Content.ReadAsStringAsync();
        Assert.That(postResponseStr, Does.Not.Contain(expectedIp));

        var id = await HarvestRecordTestData.ReadCreatedIdAsync(postResponse);

        var createdDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            testClient, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 520m,
            estimatedDiscardedQuantityKg = 10m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 320m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            correctionReason = "Audit check",
            rowVersion = createdDto.RowVersion,
            userId = fakeUserId,
            changedBy = fakeChangedBy,
            ownerId = fakeOwnerId,
            zoneId = fakeZoneId,
            changedAt = "2000-01-01T00:00:00Z"
        };

        var beforePut = Clock.GetUtcNow();
        using var putResponse = await HarvestRecordTestData.PutAsync(testClient, s.SeasonId, id, putBody);
        var afterPut = Clock.GetUtcNow();

        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);

        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.ZoneId, Is.EqualTo(s.ZoneId));
            Assert.That(history, Has.Count.EqualTo(2));

            var createEntry = history[0];
            Assert.That(createEntry.EntityType, Is.EqualTo("HarvestRecord"));
            Assert.That(createEntry.Action, Is.EqualTo("Create"));
            Assert.That(createEntry.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(createEntry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(createEntry.ChangedAt, Is.GreaterThanOrEqualTo(beforePost));
            Assert.That(createEntry.ChangedAt, Is.LessThanOrEqualTo(afterPost));
            Assert.That(createEntry.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(createEntry.ChangedFields, Is.EqualTo("HarvestDate,MeasurementUnitId,EnteredQuantity,TotalHarvestedQuantity,EstimatedDiscardedQuantity,GradeQuantities"));
            Assert.That(createEntry.OldValues, Is.Null);
            Assert.That(createEntry.Reason, Is.Null);
            Assert.That(createEntry.NewValues, Does.Not.Contain(expectedIp));
            Assert.That(createEntry.NewValues, Does.Not.Contain(fakeUserId.ToString()));
            Assert.That(createEntry.NewValues, Does.Not.Contain(fakeChangedBy.ToString()));
            Assert.That(createEntry.NewValues, Does.Not.Contain(fakeOwnerId.ToString()));
            Assert.That(createEntry.NewValues, Does.Not.Contain(fakeZoneId.ToString()));

            var updateEntry = history[1];
            Assert.That(updateEntry.EntityType, Is.EqualTo("HarvestRecord"));
            Assert.That(updateEntry.Action, Is.EqualTo("Update"));
            Assert.That(updateEntry.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(updateEntry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(updateEntry.ChangedAt, Is.GreaterThanOrEqualTo(beforePut));
            Assert.That(updateEntry.ChangedAt, Is.LessThanOrEqualTo(afterPut));
            Assert.That(updateEntry.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(updateEntry.ChangedFields, Is.EqualTo("HarvestDate,MeasurementUnitId,EnteredQuantity,TotalHarvestedQuantity,EstimatedDiscardedQuantity,GradeQuantities"));
            Assert.That(updateEntry.OldValues, Is.Not.Null);
            Assert.That(updateEntry.Reason, Is.EqualTo("Audit check"));
            Assert.That(updateEntry.NewValues, Does.Not.Contain(expectedIp));
            Assert.That(updateEntry.NewValues, Does.Not.Contain(fakeUserId.ToString()));
            Assert.That(updateEntry.NewValues, Does.Not.Contain(fakeChangedBy.ToString()));
            Assert.That(updateEntry.NewValues, Does.Not.Contain(fakeOwnerId.ToString()));
            Assert.That(updateEntry.NewValues, Does.Not.Contain(fakeZoneId.ToString()));
        });
    }

    private sealed class FixedClientIpProvider(string clientIp) : IClientIpProvider
    {
        public string ClientIp => clientIp;
    }
}
