using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestGradesSafetyIntegrationTests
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

    private async Task SeedRevenueReferenceAsync(HarvestGradeTestData.SeededOrchard seeded, Guid gradeId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seeded.SeasonId);
        var grade = await db.HarvestGrades.SingleAsync(g => g.Id == gradeId);
        var revenueResult = RevenueTransaction.Create(
            seeded.SeasonId,
            seeded.ZoneId,
            RevenueSource.Retail,
            100000m,
            DateOnly.FromDateTime(DateTime.UtcNow),
            season,
            quantity: 10m,
            harvestGradeId: grade.Id,
            unitPrice: 10000m,
            harvestGrade: grade);

        Assert.That(revenueResult.IsSuccess, Is.True, $"Create revenue must succeed: {revenueResult.Error?.Description}");
        db.RevenueTransactions.Add(revenueResult.Value);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task Update_StaleRowVersion_Returns409AndKeepsFirstWrite()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Initial Grade", 1);

        var initialDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var v1 = Convert.ToBase64String(initialDto.RowVersion);

        var firstBody = new
        {
            gradeName = "First",
            gradeOrder = 1,
            description = (string?)null,
            rowVersion = v1
        };

        using var firstResponse = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId),
            firstBody,
            HarvestGradeTestData.JsonOptions);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var secondBody = new
        {
            gradeName = "Second",
            gradeOrder = 1,
            description = (string?)null,
            rowVersion = v1
        };

        using var secondResponse = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId),
            secondBody,
            HarvestGradeTestData.JsonOptions);
        using var doc = await AssertProblemAsync(secondResponse, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.GradeName, Is.EqualTo("First"));
            var updateHistories = history.Where(h => h.Action == "Update").ToList();
            Assert.That(updateHistories, Has.Count.EqualTo(1));
            Assert.That(updateHistories[0].NewValues, Does.Contain("First"));
            Assert.That(updateHistories[0].NewValues, Does.Not.Contain("Second"));
        });
    }

    [Test]
    public async Task Retire_StaleRowVersion_Returns409AndStaysActive()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade Stale Retire", 1);

        var initialDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var v1 = Convert.ToBase64String(initialDto.RowVersion);

        var putBody = new
        {
            gradeName = "Renamed Before Retire",
            gradeOrder = 1,
            description = (string?)null,
            rowVersion = v1
        };

        using var putResponse = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId),
            putBody,
            HarvestGradeTestData.JsonOptions);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var retireBody = new
        {
            rowVersion = v1
        };

        using var retireResponse = await client.PostAsJsonAsync(
            HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId),
            retireBody,
            HarvestGradeTestData.JsonOptions);
        using var doc = await AssertProblemAsync(retireResponse, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.Status, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(history.Any(h => h.Action == "StatusChange"), Is.False);
        });
    }

    [Test]
    public async Task Delete_StaleRowVersion_Returns409AndKeepsGrade()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade Stale Delete", 1);

        var initialDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var v1 = Convert.ToBase64String(initialDto.RowVersion);

        var putBody = new
        {
            gradeName = "Renamed Before Delete",
            gradeOrder = 1,
            description = (string?)null,
            rowVersion = v1
        };

        using var putResponse = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId),
            putBody,
            HarvestGradeTestData.JsonOptions);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var deleteResponse = await client.DeleteAsync(
            HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, gradeId, v1));
        using var doc = await AssertProblemAsync(deleteResponse, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(history.Any(h => h.Action == "Delete"), Is.False);
        });
    }

    [Test]
    public async Task UnitOfWork_ConcurrentCreateWithSameName_ReturnsDuplicateName()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade A", 1);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var createResult = HarvestGrade.Create(seeded.OrchardId, seeded.VarietyId, "GRADE A", 2);
        Assert.That(createResult.IsSuccess, Is.True, "Create grade must succeed.");
        db.HarvestGrades.Add(createResult.Value);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.DuplicateName));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var matchingGrades = await verifyDb.HarvestGrades
            .AsNoTracking()
            .Where(g => g.MemberOrchardId == seeded.OrchardId && g.VarietyId == seeded.VarietyId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(matchingGrades, Has.Count.EqualTo(1));
            Assert.That(matchingGrades[0].GradeName, Is.EqualTo("Grade A"));
        });
    }

    [Test]
    public async Task UnitOfWork_QuantityReferenceAddedBeforeDeleteIsSaved_ReturnsCannotDeleteReferenced()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Race Delete Quantity", 1);

        using var scopeA = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWorkA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var grade = await dbA.HarvestGrades.SingleAsync(g => g.Id == gradeId);

        await HarvestGradeTestData.MarkGradeUsedAsync(_factory, seeded, gradeId);

        dbA.HarvestGrades.Remove(grade);

        var result = await unitOfWorkA.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.CannotDeleteReferenced));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stillExists = await verifyDb.HarvestGrades.AsNoTracking().AnyAsync(g => g.Id == gradeId);
        Assert.That(stillExists, Is.True);
    }

    [Test]
    public async Task UnitOfWork_RevenueReferenceAddedBeforeDeleteIsSaved_ReturnsCannotDeleteReferenced()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Race Delete Revenue", 1);

        using var scopeA = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWorkA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var grade = await dbA.HarvestGrades.SingleAsync(g => g.Id == gradeId);

        await SeedRevenueReferenceAsync(seeded, gradeId);

        dbA.HarvestGrades.Remove(grade);

        var result = await unitOfWorkA.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.CannotDeleteReferenced));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stillExists = await verifyDb.HarvestGrades.AsNoTracking().AnyAsync(g => g.Id == gradeId);
        Assert.That(stillExists, Is.True);
    }

    [Test]
    [NonParallelizable]
    public async Task Safety_PreCommitFault_RollsBackGradeAndAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        _factory.PublicationInterceptor.Reset();

        var gradeSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = transaction =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                gradeSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("HarvestGrades", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (gradeSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit fault after SQL write.");
            }

            return Task.CompletedTask;
        };

        var body = new
        {
            gradeName = "Fault Grade",
            gradeOrder = 1,
            description = "Pre-commit fault rollback test"
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        try
        {
            using var response = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.InternalServerError));
                Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(ApiErrorCodes.UnexpectedError));
                Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            });

            Assert.Multiple(() =>
            {
                Assert.That(gradeSqlWriteObserved, Is.True, "HarvestGrades SQL INSERT command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            var (grades, histories) = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
            Assert.Multiple(() =>
            {
                Assert.That(grades, Is.EqualTo(0), "No HarvestGrades must be written after rollback.");
                Assert.That(histories, Is.EqualTo(0), "No ChangeHistories must be written after rollback.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }

        using var retryResponse = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);
        Assert.That(retryResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var (finalGrades, finalHistories) = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(finalGrades, Is.EqualTo(1));
            Assert.That(finalHistories, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_Audit_UsesServerClockActorAndClientIp()
    {
        const string expectedIp = "203.0.113.78";
        var (initialClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IClientIpProvider>();
                services.AddScoped<IClientIpProvider>(_ => new FixedClientIpProvider(expectedIp));
            });
        });

        using var testClient = factory.CreateClient();
        testClient.DefaultRequestHeaders.Authorization = initialClient.DefaultRequestHeaders.Authorization;

        var strangeUserId = Guid.NewGuid();
        var strangeChangedBy = Guid.NewGuid();
        var strangeMemberOrchardId = Guid.NewGuid();

        var body = new
        {
            gradeName = "Audit Safety Grade",
            gradeOrder = 1,
            description = "Testing audit clock and ip",
            userId = strangeUserId,
            changedBy = strangeChangedBy,
            memberOrchardId = strangeMemberOrchardId,
            changedAt = "2000-01-01T00:00:00Z"
        };

        var before = Clock.GetUtcNow();
        using var response = await testClient.PostAsJsonAsync(
            HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId),
            body,
            HarvestGradeTestData.JsonOptions);
        var after = Clock.GetUtcNow();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.That(responseBody, Does.Not.Contain(expectedIp));

        var createdId = await HarvestGradeTestData.ReadCreatedIdAsync(response);
        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, createdId);

        Assert.That(grade, Is.Not.Null);
        Assert.That(grade!.MemberOrchardId, Is.EqualTo(seeded.OrchardId));
        Assert.That(history, Has.Count.EqualTo(1));

        var entry = history[0];
        Assert.Multiple(() =>
        {
            Assert.That(entry.EntityType, Is.EqualTo("HarvestGrade"));
            Assert.That(entry.Action, Is.EqualTo("Create"));
            Assert.That(entry.ChangedFields, Is.EqualTo("GradeName,GradeOrder,Description,Status"));
            Assert.That(entry.OldValues, Is.Null);
            Assert.That(entry.Reason, Is.Null);
            Assert.That(entry.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry.ChangedAt, Is.GreaterThanOrEqualTo(before));
            Assert.That(entry.ChangedAt, Is.LessThanOrEqualTo(after));
            Assert.That(entry.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(entry.NewValues, Does.Not.Contain(expectedIp));
            Assert.That(entry.NewValues, Does.Not.Contain(strangeMemberOrchardId.ToString()));
            Assert.That(entry.NewValues, Does.Not.Contain(strangeUserId.ToString()));
            Assert.That(entry.NewValues, Does.Not.Contain(strangeChangedBy.ToString()));
        });
    }

    private sealed class FixedClientIpProvider(string clientIp) : IClientIpProvider
    {
        public string ClientIp => clientIp;
    }
}
