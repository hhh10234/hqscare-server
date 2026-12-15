using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalExpensesSafetyIntegrationTests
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

    [Test]
    [NonParallelizable]
    public async Task Safety_PreCommitFault_RollsBackExpenseAndAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var zoneId = await OperationalExpenseTestData.SeedZoneAsync(_factory, orchardId);

        _factory.PublicationInterceptor.Reset();

        var expenseSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                expenseSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("OperationalExpenses", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (expenseSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit fault after SQL write.");
            }

            return Task.CompletedTask;
        };

        var request = new CreateOperationalExpenseRequest(
            ExpenseDate: new DateOnly(2026, 11, 11),
            Amount: 180000m,
            Category: ExpenseCategory.EquipmentRental,
            Note: "Pre-commit fault rollback test",
            RelatedCareTaskId: null,
            RelatedZoneId: zoneId,
            RelatedCropSeasonId: null);

        try
        {
            using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, request);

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
                Assert.That(expenseSqlWriteObserved, Is.True, "OperationalExpenses SQL INSERT command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            var (expenses, histories) = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
            Assert.Multiple(() =>
            {
                Assert.That(expenses, Is.EqualTo(0), "No OperationalExpenses must be written after rollback.");
                Assert.That(histories, Is.EqualTo(0), "No ChangeHistories must be written after rollback.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }

        using var retryResponse = await OperationalExpenseTestData.PostAsync(client, orchardId, request);
        Assert.That(retryResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var (finalExpenses, finalHistories) = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(finalExpenses, Is.EqualTo(1));
            Assert.That(finalHistories, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_Audit_UsesServerClockActorAndClientIp()
    {
        const string expectedIp = "203.0.113.75";
        var (initialClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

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
            expenseDate = "2026-11-11",
            amount = 320000m,
            category = "Transport",
            note = "Audit test with strange fields",
            relatedCareTaskId = (Guid?)null,
            relatedZoneId = (Guid?)null,
            relatedCropSeasonId = (Guid?)null,
            userId = strangeUserId,
            changedBy = strangeChangedBy,
            memberOrchardId = strangeMemberOrchardId,
            changedAt = "2000-01-01T00:00:00Z"
        };

        var before = Clock.GetUtcNow();
        using var response = await testClient.PostAsJsonAsync(
            OperationalExpenseTestData.ExpensesUrl(orchardId), body, OperationalExpenseTestData.JsonOptions);
        var after = Clock.GetUtcNow();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.That(responseBody, Does.Not.Contain(expectedIp));

        var createdId = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, history) = await OperationalExpenseTestData.ReloadAsync(_factory, createdId);

        Assert.That(expense.MemberOrchardId, Is.EqualTo(orchardId));
        Assert.That(history, Has.Count.EqualTo(1));

        var entry = history[0];
        Assert.Multiple(() =>
        {
            Assert.That(entry.EntityType, Is.EqualTo("OperationalExpense"));
            Assert.That(entry.Action, Is.EqualTo("Create"));
            Assert.That(entry.ChangedFields, Is.EqualTo("ExpenseDate,Amount,Category,Note,RelatedCareTaskId,RelatedZoneId,RelatedCropSeasonId"));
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
