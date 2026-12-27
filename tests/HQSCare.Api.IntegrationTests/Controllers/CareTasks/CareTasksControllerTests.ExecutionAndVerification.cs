using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class CareTasksControllerTests
{
    [Test]
    public async Task IT_EXV_001_StartScheduledCareTask_WhenValid_ShouldTransitionToInProgressAndPersistAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var request = new StartCareTaskRequest(initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("InProgress"));
            Assert.That(result.StartedAt, Is.Not.Null);
            Assert.That(result.CompletedAt, Is.Null);
            Assert.That(result.VerifiedAt, Is.Null);
            Assert.That(result.NextExpectedDate, Is.Null);
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes (SQL Server rowversion timestamp)");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.StartedAt, Is.EqualTo(result!.StartedAt));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result.RowVersion));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon starting task");

        var startAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(startAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(startAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(startAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(startAudit.ChangedFields, Does.Contain("StartedAt"));
        });
    }

    [Test]
    public async Task IT_EXV_002_StartCareTask_WhenTaskAlreadyInProgressOrCompleted_ShouldReturn409Conflict()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedInProgressTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var request = new StartCareTaskRequest(initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_003_StartCareTask_WhenRacingRequestsWithSameRowVersion_ShouldEnforceConcurrencyConflict409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var request = new StartCareTaskRequest(initialRowVersion);
        var call1 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);
        var call2 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/start", request);

        var responses = await Task.WhenAll(call1, call2);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must arrive at barrier");
            Assert.That(_interceptor.Contender2Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must trip barrier");
        });
        _interceptor.Reset();

        var successResponses = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        var conflictResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(successResponses, Has.Count.EqualTo(1), "Exactly one start request must succeed with 200 OK");
            Assert.That(conflictResponses, Has.Count.EqualTo(1), "Racing start request must fail with 409 Conflict");
        });

        var conflictBody = await conflictResponses[0].Content.ReadAsStringAsync();
        Assert.That(conflictBody, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        var successResult = await successResponses[0].Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        Assert.That(successResult, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(successResult!.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(successResult.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(successResult.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.StartedAt, Is.EqualTo(successResult!.StartedAt));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(successResult.RowVersion));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be persisted for the successful Start request");

        var startAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(startAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(startAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(startAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(startAudit.ChangedFields, Does.Contain("StartedAt"));
        });
    }

    [Test]
    public async Task IT_EXV_004_StartCareTask_WhenTaskIsForeignOrNotFound_ShouldMaskWith404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var foreignEnv = await SeedForeignEnvironmentAsync();
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbForeignTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);
        var foreignRowVersion = Convert.ToBase64String(dbForeignTask.RowVersion);

        // Case A: Foreign task
        var foreignRequest = new StartCareTaskRequest(foreignRowVersion);
        var foreignResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{foreignTask.Id}/start", foreignRequest);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFound(foreignTask.Id).Code));

        // Case B: Non-existent task ID
        var missingTaskId = Guid.NewGuid();
        var missingRequest = new StartCareTaskRequest(foreignRowVersion);
        var missingResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{missingTaskId}/start", missingRequest);

        Assert.Multiple(() =>
        {
            Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var missingBody = await missingResponse.Content.ReadAsStringAsync();
        Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFound(missingTaskId).Code));

        // DB state check: Foreign task remains unchanged
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedForeignTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedForeignTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(persistedForeignTask.StartedAt, Is.Null);
            Assert.That(persistedForeignTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedForeignTask.RowVersion), Is.EqualTo(foreignRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_009_RequestCareTaskRework_WhenCompletedTaskWithCurrent_ShouldMoveCurrentToHistoryAndReturnInProgress()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var request = new RequestCareTaskReworkRequest("Rows 3-4 missed", initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("InProgress"));
            Assert.That(result.CompletedAt, Is.Null, "SPEC ACT-03 requires action response completedAt to be null after rework");
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(persistedTask.CurrentCompletion, Is.Null, "CurrentCompletion must be cleared to null upon rework request");
            Assert.That(persistedTask.CompletionHistory, Has.Count.EqualTo(1), "Previous completion must be archived into CompletionHistory");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result!.RowVersion));
        });

        var historyRecord = persistedTask.CompletionHistory[0];
        Assert.Multiple(() =>
        {
            Assert.That(historyRecord.ReworkReason, Is.EqualTo("Rows 3-4 missed"));
            Assert.That(historyRecord.ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(historyRecord.ReworkRequestedAt, Is.Not.Null);
            Assert.That(historyRecord.CompletionNotes, Is.EqualTo("Seeded completion notes"));
            Assert.That(historyRecord.PhotoAttachmentIds, Has.Count.EqualTo(1));
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon rework");

        var reworkAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(reworkAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(reworkAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("CurrentCompletion"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("CompletionHistory"));
            Assert.That(reworkAudit.ChangedFields, Does.Contain("ReworkReason"));
        });
    }

    [Test]
    public async Task IT_EXV_010_RequestCareTaskRework_WhenTaskNotCompleted_ShouldReturn409Conflict()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var request = new RequestCareTaskReworkRequest("Valid reason", initialRowVersion);
        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", request);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_011_RequestCareTaskRework_WhenReasonOmittedOrWhitespaceOrTooLong_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        // Subcase A: Empty string
        var emptyReq = new RequestCareTaskReworkRequest("", initialRowVersion);
        var emptyResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", emptyReq);
        Assert.That(emptyResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var emptyBody = await emptyResp.Content.ReadAsStringAsync();
        Assert.That(emptyBody, Does.Contain(CareTaskValidationCodes.ReworkReasonRequired));

        // Subcase B: Whitespace-only
        var wsReq = new RequestCareTaskReworkRequest("   ", initialRowVersion);
        var wsResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", wsReq);
        Assert.That(wsResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var wsBody = await wsResp.Content.ReadAsStringAsync();
        Assert.That(wsBody, Does.Contain(CareTaskValidationCodes.ReworkReasonRequired));

        // Subcase C: Length > 500 characters
        var longReq = new RequestCareTaskReworkRequest(new string('X', 501), initialRowVersion);
        var longResp = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/rework", longReq);
        Assert.That(longResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var longBody = await longResp.Content.ReadAsStringAsync();
        Assert.That(longBody, Does.Contain(CareTaskValidationCodes.ReworkReasonMaxLength));

        // DB state check: Task remains Completed
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_012_VerifyCareTask_WhenCompletedWithResources_ShouldReconcileInventoryAndSetVerified()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // Seed additional stock for material: 20kg extra
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var mat = await setupDb.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            mat.RecordStockReceipt(20m, 50000m, _timeProvider.GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 2m,
            materialQuantity: 10m,
            cycleIntervalDays: 14);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        var verifyRequest = new VerifyCareTaskRequest(
            ResourceVerifications: [
                new ResourceVerificationItem(env.MaterialItemId, ActualQuantityUsed: 10.5m),
                new ResourceVerificationItem(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 150000.00m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        Assert.That(result, Is.Not.Null);

        var expectedNextDate = today.AddDays(14);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(task.Id));
            Assert.That(result.Status, Is.EqualTo("Verified"));
            Assert.That(result.VerifiedAt, Is.Not.Null);
            Assert.That(result.NextExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(result.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(result.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(result.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(persistedTask.VerifiedAt, Is.EqualTo(result!.VerifiedAt));
            Assert.That(persistedTask.VerifiedByUserId, Is.EqualTo(ownerId));
            Assert.That(persistedTask.TotalLaborCost, Is.EqualTo(150000.00m));
            Assert.That(persistedTask.NextExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(result.RowVersion));
        });

        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(0m), "Material reservation must be fully cleared to 0");
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(27m - 10.5m), "Material OnHand must be deducted by actual used quantity");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(0m), "Tool reservation must be fully cleared to 0");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(3m), "Tool available pool must reflect returned tools");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(0m));
        });

        // Oracle full reconciliation on TaskResources
        var taskMaterialRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
        Assert.Multiple(() =>
        {
            Assert.That(taskMaterialRes.ActualQuantityUsed, Is.EqualTo(10.5m), "Task material actual quantity used must match verification input");
            Assert.That(taskMaterialRes.ReservedQuantity, Is.EqualTo(0m), "Task material reserved quantity must be zeroed upon verification");
        });

        var taskToolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
        Assert.Multiple(() =>
        {
            Assert.That(taskToolRes.ReturnedQuantity, Is.EqualTo(2m), "Task tool returned quantity must match verification input");
            Assert.That(taskToolRes.DamagedQuantity, Is.EqualTo(0m), "Task tool damaged quantity must match verification input");
            Assert.That(taskToolRes.LostQuantity, Is.EqualTo(0m), "Task tool lost quantity must match verification input");
            Assert.That(taskToolRes.ReservedQuantity, Is.EqualTo(0m), "Task tool reserved quantity must be zeroed upon verification");
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit record must be appended upon verification");

        var verifyAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(verifyAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(verifyAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Resources"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("NextExpectedDate"));
        });
    }

    [Test]
    public async Task IT_EXV_013_VerifyCareTask_WhenToolBalanceMismatch_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 3m,
            materialQuantity: 5m);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var initialMaterial = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var initialTool = await initialDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        var initialMaterialRes = initialTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
        var initialToolRes = initialTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);

        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id);

        // Tool planned = 3m, but returned (2) + damaged (0) + lost (0) = 2 != 3
        var verifyRequest = new VerifyCareTaskRequest(
            ResourceVerifications: [
                new ResourceVerificationItem(env.MaterialItemId, ActualQuantityUsed: 5m),
                new ResourceVerificationItem(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 100000.00m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskErrors.ToolQuantityMismatch.Code));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            // Task invariants: state unchanged
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed), "Task status must remain Completed upon aborted verification");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion), "RowVersion must remain untouched");
            Assert.That(persistedTask.VerifiedAt, Is.Null, "VerifiedAt must remain null");
            Assert.That(persistedTask.VerifiedByUserId, Is.Null, "VerifiedByUserId must remain null");

            // Inventory pools: zero inventory changes per Report 5.2 row 44
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(initialMaterial.OnHandQuantity), "Material OnHand must remain untouched");
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(initialMaterial.ReservedQuantity), "Material ReservedQuantity must remain untouched");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(initialTool.ReservedQuantity), "Tool ReservedQuantity must remain untouched");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(initialTool.AvailableQuantity), "Tool AvailableQuantity must remain untouched");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(initialTool.DamagedQuantity), "Tool DamagedQuantity must remain untouched");
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(initialTool.LostQuantity), "Tool LostQuantity must remain untouched");

            // TaskResources: no partial reconciliation mutations
            var persistedMaterialRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
            Assert.That(persistedMaterialRes.ActualQuantityUsed, Is.EqualTo(initialMaterialRes.ActualQuantityUsed), "Task material actual quantity must remain untouched");
            Assert.That(persistedMaterialRes.ReservedQuantity, Is.EqualTo(initialMaterialRes.ReservedQuantity), "Task material reserved quantity must remain untouched");

            var persistedToolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            Assert.That(persistedToolRes.ReturnedQuantity, Is.EqualTo(initialToolRes.ReturnedQuantity), "Task tool returned quantity must remain untouched");
            Assert.That(persistedToolRes.DamagedQuantity, Is.EqualTo(initialToolRes.DamagedQuantity), "Task tool damaged quantity must remain untouched");
            Assert.That(persistedToolRes.LostQuantity, Is.EqualTo(initialToolRes.LostQuantity), "Task tool lost quantity must remain untouched");
            Assert.That(persistedToolRes.ReservedQuantity, Is.EqualTo(initialToolRes.ReservedQuantity), "Task tool reserved quantity must remain untouched");
        });

        var afterAuditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == task.Id);
        Assert.That(afterAuditCount, Is.EqualTo(initialAuditCount), "Zero mutation audit records must be added for rejected verification request (transaction abort)");
    }

    [Test]
    public async Task IT_EXV_014_VerifyCareTask_WhenActualVerifiedDateInFuture_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        var tomorrowInVietnam = today.AddDays(1);
        var verifyRequest = new VerifyCareTaskRequest(
            ResourceVerifications: null,
            ActualVerifiedDate: tomorrowInVietnam,
            TotalLaborCost: 0m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var errorBody = await response.Content.ReadAsStringAsync();
        Assert.That(errorBody, Does.Contain(CareTaskValidationCodes.ActualVerifiedDateFutureDate));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_015_VariantC_VerifyCareTask_WhenRacingRequestsWithSameRowVersion_ShouldEnforceConcurrencyConflict409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // Seed additional stock for material: 20kg extra
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var mat = await setupDb.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            mat.RecordStockReceipt(20m, 50000m, _timeProvider.GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        var task = await SeedCompletedTaskAsync(
            env,
            today.AddDays(1),
            addResources: true,
            toolQuantity: 2m,
            materialQuantity: 5m,
            cycleIntervalDays: 7);

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.Include(t => t.Resources).AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);
        var initialAuditCount = await initialDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var verifyRequest = new VerifyCareTaskRequest(
            ResourceVerifications: [
                new ResourceVerificationItem(env.MaterialItemId, ActualQuantityUsed: 5m),
                new ResourceVerificationItem(env.ToolItemId, ReturnedQuantity: 2m, DamagedQuantity: 0m, LostQuantity: 0m)
            ],
            ActualVerifiedDate: today,
            TotalLaborCost: 100000.00m,
            RowVersion: initialRowVersion);

        var call1 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);
        var call2 = _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        var responses = await Task.WhenAll(call1, call2);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must arrive at barrier");
            Assert.That(_interceptor.Contender2Arrived.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must trip barrier");
        });
        _interceptor.Reset();

        var successResponses = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        var conflictResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(successResponses, Has.Count.EqualTo(1), "Variant C: Exactly one Verify request must succeed with 200 OK");
            Assert.That(conflictResponses, Has.Count.EqualTo(1), "Variant C: Racing Verify request must fail with 409 Conflict");
        });

        var conflictBody = await conflictResponses[0].Content.ReadAsStringAsync();
        Assert.That(conflictBody, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        var successResult = await successResponses[0].Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        Assert.That(successResult, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(successResult!.RowVersion, Is.Not.Null);
            var tokenBytes = Convert.FromBase64String(successResult.RowVersion);
            Assert.That(tokenBytes.Length, Is.EqualTo(8), "RowVersion concurrency token must be exactly 8 bytes");
            Assert.That(successResult.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks
            .Include(t => t.Resources)
            .AsNoTracking()
            .SingleAsync(t => t.Id == task.Id);
        var persistedMaterial = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var persistedTool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(persistedTask.NextExpectedDate, Is.EqualTo(today.AddDays(7)), "NextExpectedDate calculated exactly once");
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(successResult!.RowVersion));

            // Inventory pools: deducted/cleared exactly once
            Assert.That(persistedMaterial.OnHandQuantity, Is.EqualTo(27m - 5m), "Inventory material must be deducted exactly once, preventing double posting");
            Assert.That(persistedMaterial.ReservedQuantity, Is.EqualTo(0m), "Material reservation must be cleared to 0 exactly once");
            Assert.That(persistedTool.ReservedQuantity, Is.EqualTo(0m), "Tool reservation must be cleared to 0 exactly once");
            Assert.That(persistedTool.AvailableQuantity, Is.EqualTo(3m), "Tool pool must reflect returned tools exactly once");
            Assert.That(persistedTool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(persistedTool.LostQuantity, Is.EqualTo(0m));

            // TaskResources: reconciled exactly once
            var matRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
            Assert.That(matRes.ActualQuantityUsed, Is.EqualTo(5m), "Task material actual quantity must be reconciled exactly once");
            Assert.That(matRes.ReservedQuantity, Is.EqualTo(0m), "Task material reserved quantity must be zeroed");

            var toolRes = persistedTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            Assert.That(toolRes.ReturnedQuantity, Is.EqualTo(2m), "Task tool returned quantity must be reconciled exactly once");
            Assert.That(toolRes.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(toolRes.LostQuantity, Is.EqualTo(0m));
            Assert.That(toolRes.ReservedQuantity, Is.EqualTo(0m), "Task tool reserved quantity must be zeroed");
        });

        var finalAuditCount = await verifyDb.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityId == task.Id && h.Action == "Update");
        Assert.That(finalAuditCount - initialAuditCount, Is.EqualTo(1), "Exactly one Update audit history record must be persisted for the successful Verify request");

        var verifyAudit = (await verifyDb.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityId == task.Id && h.Action == "Update")
            .ToListAsync()).Last();

        Assert.Multiple(() =>
        {
            Assert.That(verifyAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(verifyAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Status"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("Resources"));
            Assert.That(verifyAudit.ChangedFields, Does.Contain("NextExpectedDate"));
        });
    }

    [Test]
    public async Task IT_EXV_016_VerifyCareTask_WhenCallerLacksOrchardOwnerRole_ShouldReturn403Forbidden()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedCompletedTaskAsync(env, today.AddDays(1));

        using var initialScope = _factory.Services.CreateScope();
        var initialDb = initialScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var initialTask = await initialDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(initialTask.RowVersion);

        // Authenticate as non-owner role (CooperativeRepresentative per Domain Constants Roles)
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var verifyRequest = new VerifyCareTaskRequest(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 50000m,
            RowVersion: initialRowVersion);

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify", verifyRequest);

        var errorBody = await response.Content.ReadAsStringAsync();
        using var jsonDoc = JsonDocument.Parse(errorBody);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_017_VerifyCareTask_WhenTaskIsForeignOrNotFound_ShouldMaskWith404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var foreignEnv = await SeedForeignEnvironmentAsync();
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedCompletedTaskAsync(foreignEnv, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbForeignTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);
        var foreignRowVersion = Convert.ToBase64String(dbForeignTask.RowVersion);

        // Case A: Foreign task verification
        var foreignRequest = new VerifyCareTaskRequest(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 0m,
            RowVersion: foreignRowVersion);

        var foreignResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{foreignTask.Id}/verify", foreignRequest);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFound(foreignTask.Id).Code));

        // Case B: Non-existent task verification
        var missingTaskId = Guid.NewGuid();
        var missingRequest = new VerifyCareTaskRequest(
            ResourceVerifications: null,
            ActualVerifiedDate: today,
            TotalLaborCost: 0m,
            RowVersion: foreignRowVersion);

        var missingResponse = await _client.PostAsJsonAsync($"/api/care-tasks/{missingTaskId}/verify", missingRequest);

        Assert.Multiple(() =>
        {
            Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var missingBody = await missingResponse.Content.ReadAsStringAsync();
        Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFound(missingTaskId).Code));

        // DB state check: Foreign task remains Completed
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedForeignTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == foreignTask.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persistedForeignTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(persistedForeignTask.VerifiedAt, Is.Null);
            Assert.That(persistedForeignTask.RowVersion.Length, Is.EqualTo(8));
            Assert.That(Convert.ToBase64String(persistedForeignTask.RowVersion), Is.EqualTo(foreignRowVersion));
        });
    }

    [Test]
    public async Task IT_EXV_OD1_VerifyCareTask_WhenExpectedCareIsRecurringOrOneTime_ShouldRolloverRecurringAndKeepOneTimeUnchanged()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        Guid recurringTaskId;
        Guid oneTimeTaskId;
        Guid recurringEcId;
        Guid oneTimeEcId;
        DateOnly initialOneTimeDate;
        string recurringRowVersion;
        string oneTimeRowVersion;

        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.Zone)
                .SingleAsync(s => s.Id == env.CropSeasonId && s.ZoneId == env.ZoneId);
            var stage = await db.CropSeasonStages
                .SingleAsync(s => s.Id == env.CropSeasonStageId && s.CropSeasonId == season.Id);
            var zone = season.Zone!;
            var expectedCares = await db.ExpectedCares
                .Where(ec => ec.CropSeasonStageId == stage.Id)
                .Include(ec => ec.CareAction)
                .ToListAsync();

            var recurringEc = expectedCares.Single(ec => ec.CareAction!.Recurrence == CareActionRecurrence.Recurring);
            var oneTimeEc = expectedCares.Single(ec => ec.CareAction!.Recurrence == CareActionRecurrence.OneTime);

            recurringEcId = recurringEc.Id;
            oneTimeEcId = oneTimeEc.Id;
            initialOneTimeDate = oneTimeEc.ExpectedDate;

            var scheduledRecurringDate = today.AddDays(3);
            recurringEc.UpdateDate(scheduledRecurringDate, recurringEc.CareAction!.AllowedToleranceDays);
            var recurringResult = CareTask.CreateRoutine(
                env.OrchardId,
                env.CropSeasonId,
                env.CropSeasonStageId,
                CareTaskTargetScope.Zone,
                scheduledRecurringDate,
                CareTaskExecutionMethod.Personal,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: recurringEc.Id,
                expectedCare: recurringEc,
                targetZoneId: zone.Id,
                targetZone: zone,
                cycleIntervalDays: recurringEc.CareAction.CycleIntervalDays);
            Assert.That(recurringResult.IsSuccess, Is.True,
                () => $"Recurring task fixture rejected: {recurringResult.Error.Code}");
            var recurringTask = recurringResult.Value;

            Assert.That(recurringTask.Start(now.AddHours(-2)).IsSuccess, Is.True);
            Assert.That(recurringTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "Recurring done early").IsSuccess, Is.True);

            var oneTimeResult = CareTask.CreateRoutine(
                env.OrchardId,
                env.CropSeasonId,
                env.CropSeasonStageId,
                CareTaskTargetScope.Zone,
                initialOneTimeDate,
                CareTaskExecutionMethod.Personal,
                cropSeason: season,
                cropSeasonStage: stage,
                expectedCareId: oneTimeEc.Id,
                expectedCare: oneTimeEc,
                targetZoneId: zone.Id,
                targetZone: zone,
                cycleIntervalDays: null);
            Assert.That(oneTimeResult.IsSuccess, Is.True,
                () => $"One-time task fixture rejected: {oneTimeResult.Error.Code}");
            var oneTimeTask = oneTimeResult.Value;

            Assert.That(oneTimeTask.Start(now.AddHours(-2)).IsSuccess, Is.True);
            Assert.That(oneTimeTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "OneTime done").IsSuccess, Is.True);

            await db.CareTasks.AddRangeAsync(recurringTask, oneTimeTask);
            await db.SaveChangesAsync();

            recurringTaskId = recurringTask.Id;
            oneTimeTaskId = oneTimeTask.Id;
            recurringRowVersion = Convert.ToBase64String(recurringTask.RowVersion);
            oneTimeRowVersion = Convert.ToBase64String(oneTimeTask.RowVersion);
        }

        var recurringResponse = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{recurringTaskId}/verify",
            new VerifyCareTaskRequest(null, ActualVerifiedDate: today, TotalLaborCost: null, RowVersion: recurringRowVersion));
        var oneTimeResponse = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{oneTimeTaskId}/verify",
            new VerifyCareTaskRequest(null, ActualVerifiedDate: today, TotalLaborCost: null, RowVersion: oneTimeRowVersion));

        Assert.Multiple(() =>
        {
            Assert.That(recurringResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(oneTimeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });

        var recurringDto = await recurringResponse.Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);
        var oneTimeDto = await oneTimeResponse.Content.ReadFromJsonAsync<CareTaskActionResponse>(JsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedRecurringEc = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == recurringEcId);
        var persistedOneTimeEc = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == oneTimeEcId);

        Assert.Multiple(() =>
        {
            Assert.That(recurringDto?.NextExpectedDate, Is.EqualTo(today.AddDays(14)));
            Assert.That(persistedRecurringEc.ExpectedDate, Is.EqualTo(today.AddDays(14)));
            Assert.That(oneTimeDto?.NextExpectedDate, Is.Null);
            Assert.That(persistedOneTimeEc.ExpectedDate, Is.EqualTo(initialOneTimeDate));
        });
    }



    // Fixture Helpers
}
