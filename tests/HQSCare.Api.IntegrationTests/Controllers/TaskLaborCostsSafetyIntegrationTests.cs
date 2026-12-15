using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class TaskLaborCostsSafetyIntegrationTests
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
    public void OneTimeTearDown() => _factory.Dispose();

    [Test]
    public async Task Safety_StaleRowVersion_Returns409WithoutWriting()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var v1Dto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var v1 = v1Dto.RowVersion;

        var firstPut = new RecordTaskLaborCostRequest(200000m, null, null, v1);
        using var resp1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, firstPut);
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var stalePut = new RecordTaskLaborCostRequest(900000m, null, "Late edit", v1);
        using var resp2 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, stalePut);

        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(resp2.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = JsonDocument.Parse(await resp2.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.Conflict));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });

        var (reloaded, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.TotalLaborCost, Is.EqualTo(200000m));
            Assert.That(history, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_ReplayedRequest_Returns409AndRecordsOnce()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var rv = dto.RowVersion;

        var req = new RecordTaskLaborCostRequest(200000m, null, null, rv);
        using var resp1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, req);
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var resp2 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, req);
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(resp2.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = JsonDocument.Parse(await resp2.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.Conflict));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });

        var (reloaded, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.TotalLaborCost, Is.EqualTo(200000m));
            Assert.That(history, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_ConcurrentWrites_OnlyOneSucceedsAndOneReturns409()
    {
        var (initialClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto = await TaskLaborCostTestData.GetLaborCostAsync(initialClient, orchardId, taskId);
        var rv = dto.RowVersion;

        var barrierState = new LaborCostBarrierState();

        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ICareTaskRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<ICareTaskRepository>(sp =>
                    {
                        var inner = (ICareTaskRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new LaborCostBarrierCareTaskRepository(inner, barrierState);
                    });
                }
            });
        });

        var authHeader = initialClient.DefaultRequestHeaders.Authorization!;

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = authHeader;
        client2.DefaultRequestHeaders.Authorization = authHeader;

        var req1 = new RecordTaskLaborCostRequest(300000m, null, null, rv);
        var req2 = new RecordTaskLaborCostRequest(400000m, null, null, rv);

        var task1 = client1.PutAsJsonAsync(TaskLaborCostTestData.LaborCostUrl(orchardId, taskId), req1, TaskLaborCostTestData.JsonOptions);
        var task2 = client2.PutAsJsonAsync(TaskLaborCostTestData.LaborCostUrl(orchardId, taskId), req2, TaskLaborCostTestData.JsonOptions);

        var responses = await Task.WhenAll(task1, task2);
        try
        {
            Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
                "Barrier must confirm exactly 2 concurrent requests reached GetForUpdateAsync before release.");

            var statusCodes = responses.Select(r => r.StatusCode).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(statusCodes, Does.Contain(HttpStatusCode.OK), "Exactly one request must succeed with 200 OK.");
                Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The colliding request must fail with 409 Conflict.");
            });

            var conflictResponse = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.That(conflictResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

            using var doc = JsonDocument.Parse(await conflictResponse.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.Conflict));
                Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
                Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            });

            var (reloaded, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);

            var req1Won = responses[0].StatusCode == HttpStatusCode.OK;
            var expectedCost = req1Won ? 300000m : 400000m;

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.TotalLaborCost, Is.EqualTo(expectedCost));
                Assert.That(history, Has.Count.EqualTo(1));
            });

            using var newValuesDoc = JsonDocument.Parse(history[0].NewValues!);
            var rootNew = newValuesDoc.RootElement;
            Assert.That(rootNew.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(expectedCost));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    [NonParallelizable]
    public async Task Safety_PreCommitFault_RollsBackCostAndAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var freshDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        _factory.PublicationInterceptor.Reset();

        var taskSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                taskSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("CareTasks", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("UPDATE", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (taskSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit fault after SQL write.");
            }

            return Task.CompletedTask;
        };

        var request = new RecordTaskLaborCostRequest(450000m, null, null, freshDto.RowVersion);

        try
        {
            using var response = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, request);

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
                Assert.That(taskSqlWriteObserved, Is.True, "CareTasks SQL UPDATE command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            var (reloaded, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.TotalLaborCost, Is.Null, "TotalLaborCost must be rolled back to null.");
                Assert.That(reloaded.RowVersion, Is.EqualTo(freshDto.RowVersion), "RowVersion must be completely unchanged.");
                Assert.That(history, Has.Count.EqualTo(0), "No audit history must exist after rollback.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }

        using var retryResponse = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, request);
        Assert.That(retryResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (finalReloaded, finalHistory) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(finalReloaded.TotalLaborCost, Is.EqualTo(450000m));
            Assert.That(finalHistory, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_Audit_UsesServerClockActorAndClientIp()
    {
        const string expectedIp = "203.0.113.74";
        var (initialClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var freshDto = await TaskLaborCostTestData.GetLaborCostAsync(initialClient, orchardId, taskId);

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

        var body = new
        {
            totalLaborCost = 275000m,
            laborCostNote = "Audit note",
            rowVersion = freshDto.RowVersion,
            userId = Guid.NewGuid(),
            changedBy = Guid.NewGuid(),
            changedAt = "2000-01-01T00:00:00Z"
        };

        var before = Clock.GetUtcNow();
        using var response = await testClient.PutAsJsonAsync(
            TaskLaborCostTestData.LaborCostUrl(orchardId, taskId), body, TaskLaborCostTestData.JsonOptions);
        var after = Clock.GetUtcNow();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.That(responseBody, Does.Not.Contain(expectedIp));

        var (task, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);

        Assert.That(history, Has.Count.EqualTo(1));
        var entry = history[0];

        Assert.Multiple(() =>
        {
            Assert.That(entry.EntityType, Is.EqualTo("CareTask"));
            Assert.That(entry.Action, Is.EqualTo("Update"));
            Assert.That(entry.ChangedFields, Is.EqualTo("TotalLaborCost,LaborCostNote"));
            Assert.That(entry.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry.ChangedAt, Is.GreaterThanOrEqualTo(before));
            Assert.That(entry.ChangedAt, Is.LessThanOrEqualTo(after));
            Assert.That(entry.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(entry.Reason, Is.Null);
            Assert.That(entry.OldValues, Does.Not.Contain(expectedIp));
            Assert.That(entry.NewValues, Does.Not.Contain(expectedIp));
            Assert.That(task.LaborCostNote, Is.EqualTo("Audit note"));
            Assert.That(task.LaborCostNote, Does.Not.Contain(expectedIp));
        });
    }

    private sealed class FixedClientIpProvider(string clientIp) : IClientIpProvider
    {
        public string ClientIp => clientIp;
    }

    public sealed class LaborCostBarrierState
    {
        private int _totalCallCount;
        private int _arrivedCount;
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();

        public int TotalCallCount => _totalCallCount;
        public int ArrivedCount => _arrivedCount;
        public int ArrivedBeforeRelease { get; private set; }

        public bool ShouldWait() => Interlocked.Increment(ref _totalCallCount) <= 2;

        public async Task SignalAndWaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Task waitTask;
            lock (_lock)
            {
                _arrivedCount++;
                if (_arrivedCount == 2)
                {
                    ArrivedBeforeRelease = _arrivedCount;
                    _bothArrived.TrySetResult();
                }

                waitTask = _bothArrived.Task;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));

            if (completedTask != waitTask)
            {
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for 2 concurrent requests to arrive at GetForUpdateAsync.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class LaborCostBarrierCareTaskRepository(
        ICareTaskRepository inner,
        LaborCostBarrierState barrierState) : ICareTaskRepository
    {
        public Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetByIdAsync(id, ct);

        public async Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            var task = await inner.GetForUpdateAsync(id, originalRowVersion, ct);
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(20), ct);
            }
            return task;
        }

        public Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetWithDetailsByIdAsync(id, ct);

        public Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default)
            => inner.HasActiveTasksByFindingIdAsync(findingId, ct);

        public Task AddAsync(CareTask careTask, CancellationToken ct = default)
            => inner.AddAsync(careTask, ct);
    }
}
