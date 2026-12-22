using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
    public async Task UpdateDetails_HappyPath_AndFullResourceMatrix()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2), addResources: true);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case A: PlannedResources = null keeps existing resources
        var reqKeepResources = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Updated instructions",
            Notes = "Updated notes",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            PlannedResources = null,
            RowVersion = rowVersion
        };
        var respKeep = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqKeepResources);
        Assert.That(respKeep.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyKeep = await respKeep.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(JsonOptions);
        Assert.That(bodyKeep, Is.Not.Null);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var toolRes = dbTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            var matRes = dbTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(2), "PlannedResources = null must keep existing resources.");
                Assert.That(toolRes.PlannedQuantity, Is.EqualTo(5m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(matRes.PlannedQuantity, Is.EqualTo(10m));
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(10m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(3m), "Tool pool reservation must remain unchanged.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(10m), "Material pool reservation must remain unchanged.");
                Assert.That(dbTask.WorkInstructions, Is.EqualTo("Updated instructions"));
                Assert.That(dbTask.Notes, Is.EqualTo("Updated notes"));
                Assert.That(dbTask.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case A2: Omitted plannedResources in JSON keeps existing resources
        var jsonOmitted = $$"""
        {
            "workInstructions": "Instructions with omitted resources",
            "notes": "Notes with omitted resources",
            "executionMethod": "Worker",
            "rowVersion": "{{rowVersion}}"
        }
        """;
        var contentOmitted = new StringContent(jsonOmitted, Encoding.UTF8, "application/json");
        var respOmitted = await _client.PutAsync($"/api/care-tasks/{task.Id}/details", contentOmitted);
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var toolRes = dbTask.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
            var matRes = dbTask.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(2), "Omitted plannedResources must keep existing resources.");
                Assert.That(toolRes.PlannedQuantity, Is.EqualTo(5m));
                Assert.That(toolRes.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(matRes.PlannedQuantity, Is.EqualTo(10m));
                Assert.That(matRes.ReservedQuantity, Is.EqualTo(10m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(3m), "Tool pool reservation must remain unchanged.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(10m), "Material pool reservation must remain unchanged.");
                Assert.That(dbTask.WorkInstructions, Is.EqualTo("Instructions with omitted resources"));
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case Delta: Array replacement / delta (Tool quantity changed to 2, Material removed)
        var reqDelta = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Delta replacement instructions",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 2m }],
            RowVersion = rowVersion
        };
        var respDelta = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqDelta);
        Assert.That(respDelta.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Has.Count.EqualTo(1));
                Assert.That(dbTask.Resources.First().InventoryItemId, Is.EqualTo(env.ToolItemId));
                Assert.That(dbTask.Resources.First().PlannedQuantity, Is.EqualTo(2m));
                Assert.That(dbTask.Resources.First().ReservedQuantity, Is.EqualTo(2m));
                Assert.That(tool.ReservedQuantity, Is.EqualTo(2m), "Tool reserved quantity must reflect new allocation.");
                Assert.That(material.ReservedQuantity, Is.EqualTo(0m), "Removed material must release previous reservation.");
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case B: PlannedResources = [] releases all own reservations
        var reqClearResources = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Cleared resources",
            Notes = "Empty resources",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [],
            RowVersion = rowVersion
        };
        var respClear = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqClearResources);
        Assert.That(respClear.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            var toolAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var materialAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Resources, Is.Empty, "PlannedResources = [] must release all own reservations.");
                Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(0m), "Pool tool reservation must be released to 0m.");
                Assert.That(materialAfter.ReservedQuantity, Is.EqualTo(0m), "Pool material reservation must be released to 0m.");
            });
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        // Case C: When status is not Scheduled (e.g. InProgress) -> 409 Conflict
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            db.Entry(dbTask).Property(t => t.Status).CurrentValue = CareTaskStatus.InProgress;
            await db.SaveChangesAsync();
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var reqLocked = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Cannot update in progress",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion
        };
        var respLocked = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqLocked);
        Assert.That(respLocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task UpdateNotes_WhenStatusScheduledOrInProgress_Returns200OK()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            _timeProvider.GetVietnamToday().AddDays(2),
            status: CareTaskStatus.InProgress);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var rowVersion = Convert.ToBase64String(dbTask.RowVersion);

        var request = new UpdateCareTaskNotesRequest
        {
            Notes = "Field observation update",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var body = await response.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(body!.Id, Is.EqualTo(task.Id));
            Assert.That(body.Notes, Is.EqualTo("Field observation update"));
            Assert.That(Convert.FromBase64String(body.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task TerminalStates_UpdateNotesAndDetails_Returns409AndPerformsZeroMutations()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var terminalStatuses = new[] { CareTaskStatus.Completed, CareTaskStatus.Verified, CareTaskStatus.Cancelled };

        foreach (var status in terminalStatuses)
        {
            var task = await SeedRoutineTaskAsync(
                env,
                CareTaskTargetScope.Zone,
                _timeProvider.GetVietnamToday().AddDays(2),
                status: status,
                addResources: true);

            string rowVersion;
            string originalNotes;
            string originalInstructions;
            int auditCountBefore;
            decimal toolReservedBefore;
            decimal materialReservedBefore;
            var resourcesBefore = new List<(Guid Id, Guid InventoryItemId, decimal PlannedQuantity, decimal ReservedQuantity)>();
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
                var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
                var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

                rowVersion = Convert.ToBase64String(dbTask.RowVersion);
                originalNotes = dbTask.Notes ?? string.Empty;
                originalInstructions = dbTask.WorkInstructions ?? string.Empty;
                auditCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityId == task.Id);
                toolReservedBefore = tool.ReservedQuantity;
                materialReservedBefore = material.ReservedQuantity;
                resourcesBefore = dbTask.Resources
                    .Select(r => (r.Id, r.InventoryItemId, r.PlannedQuantity, r.ReservedQuantity))
                    .OrderBy(r => r.InventoryItemId)
                    .ToList();
            }

            // Attempt Notes update
            var reqNotes = new UpdateCareTaskNotesRequest
            {
                Notes = $"Attempted note on {status}",
                RowVersion = rowVersion
            };
            var respNotes = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqNotes);
            Assert.That(respNotes.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), $"Updating notes on terminal status {status} must return 409.");
            var probNotes = await respNotes.Content.ReadAsStringAsync();
            Assert.That(probNotes, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));

            // Attempt Details update
            var reqDetails = new UpdateCareTaskDetailsRequest
            {
                WorkInstructions = $"Attempted instructions on {status}",
                ExecutionMethod = CareTaskExecutionMethod.Personal,
                RowVersion = rowVersion
            };
            var respDetails = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqDetails);
            Assert.That(respDetails.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), $"Updating details on terminal status {status} must return 409.");

            // Verify ZERO mutations persisted
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
                var auditCountAfter = await db.ChangeHistories.CountAsync(h => h.EntityId == task.Id);
                var toolAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
                var materialAfter = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
                var resourcesAfter = dbTask.Resources
                    .Select(r => (r.Id, r.InventoryItemId, r.PlannedQuantity, r.ReservedQuantity))
                    .OrderBy(r => r.InventoryItemId)
                    .ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(dbTask.Notes ?? string.Empty, Is.EqualTo(originalNotes), $"Notes must not be mutated for {status}.");
                    Assert.That(dbTask.WorkInstructions ?? string.Empty, Is.EqualTo(originalInstructions), $"WorkInstructions must not be mutated for {status}.");
                    Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(rowVersion), $"RowVersion must not be mutated for {status}.");
                    Assert.That(dbTask.Status, Is.EqualTo(status), $"Status must remain {status}.");
                    Assert.That(auditCountAfter, Is.EqualTo(auditCountBefore), $"Zero change histories must be recorded for failed terminal updates on {status}.");
                    Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(toolReservedBefore), $"Tool reservations must not change for {status}.");
                    Assert.That(materialAfter.ReservedQuantity, Is.EqualTo(materialReservedBefore), $"Material reservations must not change for {status}.");
                    Assert.That(resourcesAfter, Has.Count.EqualTo(resourcesBefore.Count), $"Resource count must remain {resourcesBefore.Count} for {status}.");
                    for (int i = 0; i < resourcesBefore.Count; i++)
                    {
                        Assert.That(resourcesAfter[i].Id, Is.EqualTo(resourcesBefore[i].Id), $"Resource Id must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].InventoryItemId, Is.EqualTo(resourcesBefore[i].InventoryItemId), $"InventoryItemId must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].PlannedQuantity, Is.EqualTo(resourcesBefore[i].PlannedQuantity), $"PlannedQuantity must not mutate for {status}.");
                        Assert.That(resourcesAfter[i].ReservedQuantity, Is.EqualTo(resourcesBefore[i].ReservedQuantity), $"ReservedQuantity must not mutate for {status}.");
                    }
                });
            }
        }
    }

    [Test]
    public async Task Reschedule_WhenPastExecutionDate_Returns400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var rowVersion = Convert.ToBase64String(dbTask.RowVersion);

        var pastDate = _timeProvider.GetVietnamToday().AddDays(-1);
        var request = new RescheduleCareTaskRequest
        {
            NewExecutionDate = pastDate,
            Reason = "Dời về quá khứ",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/reschedule", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Cancel_HappyPath_ReleasesOwnReservationsAndDeactivatesInvitation()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            _timeProvider.GetVietnamToday().AddDays(2),
            addResources: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            dbTask.ActivateInvitation("invitationHash123", "protectedToken123");
            await db.SaveChangesAsync();
        }

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var request = new CancelCareTaskRequest
        {
            CancellationReason = "Dừng kế hoạch chăm sóc đợt này",
            RowVersion = rowVersion
        };

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/cancel", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var body = await response.Content.ReadFromJsonAsync<CancelCareTaskResponse>(JsonOptions);
        Assert.That(body, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(body!.Id, Is.EqualTo(task.Id));
            Assert.That(body.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(body.CancellationReason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));
            Assert.That(Convert.FromBase64String(body.RowVersion), Has.Length.EqualTo(8));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);
            Assert.Multiple(() =>
            {
                Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
                Assert.That(dbTask.CancellationReason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));
                Assert.That(dbTask.IsInvitationActive, Is.False, "Cancelling care task must deactivate worker invitation.");
                Assert.That(dbTask.Resources.All(r => r.ReservedQuantity == 0m), Is.True, "All own reservations must be released.");
            });
        }
    }


    // W4 - Pool Isolation & Transaction Rollback Oracles

    [Test]
    public async Task Cancel_PoolIsolation_ExactOwnAndPoolDeltasForToolAndMaterial()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        const decimal taskAToolQuantity = 1m;
        const decimal taskAMaterialQuantity = 2m;
        const decimal taskBToolQuantity = 1m;
        const decimal taskBMaterialQuantity = 3m;

        // Seed Task A and Task B with explicit separate resource reservations
        var taskA = await SeedRoutineTaskAsync(
            env, CareTaskTargetScope.Zone, today.AddDays(2),
            toolQuantity: taskAToolQuantity, materialQuantity: taskAMaterialQuantity);
        var taskB = await SeedRoutineTaskAsync(
            env, CareTaskTargetScope.Zone, today.AddDays(3),
            toolQuantity: taskBToolQuantity, materialQuantity: taskBMaterialQuantity);

        string rowVersionA;
        decimal toolPoolBefore;
        decimal materialPoolBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTaskA = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskA.Id);
            var tool = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);

            rowVersionA = Convert.ToBase64String(dbTaskA.RowVersion);
            toolPoolBefore = tool.AvailableQuantity;
            materialPoolBefore = material.MaterialAvailableQuantity;
        }

        var cancelRequest = new CancelCareTaskRequest
        {
            CancellationReason = "Hủy riêng Task A",
            RowVersion = rowVersionA
        };

        var response = await _client.PostAsJsonAsync($"/api/care-tasks/{taskA.Id}/cancel", cancelRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTaskA = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == taskA.Id);
            var dbTaskB = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == taskB.Id);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            Assert.Multiple(() =>
            {
                // Task A reservations released to zero
                Assert.That(dbTaskA.Status, Is.EqualTo(CareTaskStatus.Cancelled));
                Assert.That(dbTaskA.Resources.All(r => r.ReservedQuantity == 0m), Is.True, "Task A reservations must be fully released.");

                // Task B reservations remain EXACTLY intact
                Assert.That(dbTaskB.Status, Is.EqualTo(CareTaskStatus.Scheduled));
                var taskBToolRes = dbTaskB.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
                var taskBMaterialRes = dbTaskB.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);
                Assert.That(taskBToolRes.ReservedQuantity, Is.EqualTo(taskBToolQuantity), "Task B tool reservation must remain unchanged.");
                Assert.That(taskBMaterialRes.ReservedQuantity, Is.EqualTo(taskBMaterialQuantity), "Task B material reservation must remain unchanged.");

                // Pool available quantities increase by EXACTLY Task A's released quantities
                Assert.That(tool.AvailableQuantity, Is.EqualTo(toolPoolBefore + taskAToolQuantity), "Tool available quantity must increase exactly by Task A's tool quantity.");
                Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(materialPoolBefore + taskAMaterialQuantity), "Material available quantity must increase exactly by Task A's material quantity.");
            });
        }
    }

    [Test]
    public async Task CreateRoutine_TransactionRollback_AllEntitiesRolledBackOnCommitFailure()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        decimal toolAvailableBefore;
        decimal materialAvailableBefore;
        int auditCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tool = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            toolAvailableBefore = tool.AvailableQuantity;
            materialAvailableBefore = material.MaterialAvailableQuantity;
            auditCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityType == "CareTask");
        }

        var request = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.ToolItemId, PlannedQuantity = 1 },
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2m }
            ]
        };

        // Simulate database commit transaction failure via test interceptor
        _interceptor.FailNextCommit = true;

        var response = await _client.PostAsJsonAsync("/api/care-tasks", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError), "Commit failure must produce 500 InternalServerError.");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.GreaterThanOrEqualTo(1), "Precommit fault must actually be hit.");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tasksCount = await verifyDb.CareTasks.CountAsync(t => t.CropSeasonId == env.CropSeasonId);
        var auditCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityType == "CareTask");
        var toolAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
        var materialAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);

        Assert.Multiple(() =>
        {
            Assert.That(tasksCount, Is.EqualTo(0), "Transaction must roll back: no partial task entity may be saved.");
            Assert.That(auditCount, Is.EqualTo(auditCountBefore), "Transaction must roll back: no orphan audit history may be saved.");
            Assert.That(toolAfter.AvailableQuantity, Is.EqualTo(toolAvailableBefore), "Tool available quantity must remain untouched.");
            Assert.That(materialAfter.MaterialAvailableQuantity, Is.EqualTo(materialAvailableBefore), "Material available quantity must remain untouched.");
        });
    }


    // W5 - Concurrency, Token Reuse & Validation Bounds

    [Test]
    public async Task Mutations_Concurrency_SimultaneousWritesAndSequentialTokenReuse()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        string originalToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            originalToken = Convert.ToBase64String(dbTask.RowVersion);
        }

        // --- Case 1: Simultaneous competing writes on same task using initial rowVersion ---
        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var req1 = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Simultaneous update A",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            RowVersion = originalToken
        };
        var req2 = new UpdateCareTaskNotesRequest
        {
            Notes = "Simultaneous update B",
            RowVersion = originalToken
        };

        var taskA = _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", req1);
        var taskB = _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", req2);

        var responses = await Task.WhenAll(taskA, taskB);
        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must have arrived at barrier.");
            Assert.That(_interceptor.Contender2Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must have arrived at barrier.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task.Id), "Barrier must record arrival of contested task context before commit.");
        });
        _interceptor.Reset();

        var okResponse = responses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.OK);
        var conflictResponse = responses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.That(okResponse, Is.Not.Null, "Exactly one concurrent contender must commit successfully with 200 OK.");
        Assert.That(conflictResponse, Is.Not.Null, "The competing concurrent contender must receive 409 Conflict.");
        var probConflict = await conflictResponse!.Content.ReadAsStringAsync();
        Assert.That(probConflict, Does.Contain(CommonErrors.ConcurrencyConflict.Code));

        // Get the committed token from the winner
        string committedToken;
        if (okResponse == responses[0])
        {
            var body = await okResponse.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(JsonOptions);
            committedToken = body!.RowVersion;
        }
        else
        {
            var body = await okResponse.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(JsonOptions);
            committedToken = body!.RowVersion;
        }
        Assert.That(committedToken, Is.Not.EqualTo(originalToken));

        // Sequential reuse: update using committedToken must succeed and return newestToken
        var reqReuse = new UpdateCareTaskNotesRequest
        {
            Notes = "Reusing committed response token",
            RowVersion = committedToken
        };
        var respReuse = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqReuse);
        Assert.That(respReuse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyReuse = await respReuse.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(JsonOptions);
        Assert.That(bodyReuse, Is.Not.Null);
        var newestToken = bodyReuse!.RowVersion;
        Assert.That(newestToken, Is.Not.EqualTo(committedToken));

        // Reusing committedToken (now stale) must receive 409 Conflict
        var respReuseOld = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqReuse);
        Assert.That(respReuseOld.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        // Malformed rowVersion returns 400 BadRequest with RowVersionInvalid
        var reqMalformed = new UpdateCareTaskNotesRequest
        {
            Notes = "Malformed token",
            RowVersion = "invalid-token"
        };
        var respMalformed = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", reqMalformed);
        Assert.That(respMalformed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probMalformed = await respMalformed.Content.ReadAsStringAsync();
        Assert.That(probMalformed, Does.Contain(CareTaskValidationCodes.RowVersionInvalid));

        // --- Case 2: Simultaneous competing reservation on same inventory pool ---
        var task1 = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(3));
        var task2 = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(3));

        string task1Token;
        string task2Token;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            task1Token = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task1.Id)).RowVersion);
            task2Token = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task2.Id)).RowVersion);
        }

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var reqTask1 = new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            WorkInstructions = "Contender 1 instructions",
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 3m }],
            RowVersion = task1Token
        };
        var reqTask2 = new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            WorkInstructions = "Contender 2 instructions",
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }],
            RowVersion = task2Token
        };

        var call1 = _client.PutAsJsonAsync($"/api/care-tasks/{task1.Id}/details", reqTask1);
        var call2 = _client.PutAsJsonAsync($"/api/care-tasks/{task2.Id}/details", reqTask2);

        var inventoryContenderResponses = await Task.WhenAll(call1, call2);
        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.Contender1Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 1 must have arrived at barrier.");
            Assert.That(_interceptor.Contender2Arrived?.Task.IsCompletedSuccessfully, Is.True, "Contender 2 must have arrived at barrier.");
            Assert.That(_interceptor.ArrivedInventoryItemIds, Does.Contain(env.MaterialItemId), "Barrier must record arrival of contested inventory item context before commit.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task1.Id), "Barrier must record arrival of contender task 1.");
            Assert.That(_interceptor.ArrivedTaskIds, Does.Contain(task2.Id), "Barrier must record arrival of contender task 2.");
        });
        _interceptor.Reset();

        var invOk = inventoryContenderResponses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.OK);
        var invConflict = inventoryContenderResponses.FirstOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.That(invOk, Is.Not.Null, () => $"One inventory contender must commit successfully. Resp1: {inventoryContenderResponses[0].StatusCode}, Resp2: {inventoryContenderResponses[1].StatusCode}");
        Assert.That(invConflict, Is.Not.Null, "The competing task modifying the same inventory item concurrently must receive 409.");
        var probInvConflict = await invConflict!.Content.ReadAsStringAsync();
        Assert.That(probInvConflict, Does.Contain(CommonErrors.ConcurrencyConflict.Code), "Conflict response must contain ConcurrencyConflict error code.");

        bool task1Won = inventoryContenderResponses[0].StatusCode == HttpStatusCode.OK;
        var winnerTask = task1Won ? task1 : task2;
        var loserTask = task1Won ? task2 : task1;
        decimal expectedWinnerQty = task1Won ? 3m : 4m;
        string loserInitialToken = task1Won ? task2Token : task1Token;
        string winnerInitialToken = task1Won ? task1Token : task2Token;

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var material = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.That(material.ReservedQuantity, Is.EqualTo(expectedWinnerQty), "Pool reserved quantity must match the winning contender.");
            Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(7m - expectedWinnerQty), "Pool available quantity must reflect winning delta from initial 7m.");

            var winnerDb = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == winnerTask.Id);
            Assert.That(winnerDb.Resources, Has.Count.EqualTo(1), "Winner task must have its resource allocated.");
            Assert.That(winnerDb.Resources.First().PlannedQuantity, Is.EqualTo(expectedWinnerQty));
            Assert.That(winnerDb.Resources.First().ReservedQuantity, Is.EqualTo(expectedWinnerQty));
            Assert.That(Convert.ToBase64String(winnerDb.RowVersion), Is.Not.EqualTo(winnerInitialToken), "Winner RowVersion must be updated.");

            var winnerAudits = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == winnerTask.Id && h.Action == "Update");
            Assert.That(winnerAudits, Is.GreaterThanOrEqualTo(1), "Winner task must record an update change history.");

            var loserDb = await verifyDb.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == loserTask.Id);
            Assert.That(loserDb.Resources, Is.Empty, "Losing contender must have 0 resources persisted (no partial commit).");
            Assert.That(Convert.ToBase64String(loserDb.RowVersion), Is.EqualTo(loserInitialToken), "Losing contender RowVersion must remain unmodified.");

            var loserAudits = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == loserTask.Id && h.Action == "Update");
            Assert.That(loserAudits, Is.Zero, "Zero update change histories must be recorded for losing contender.");
        }
    }

    [Test]
    public async Task Mutations_DecimalPrecisionAndScaleValidation_Returns400()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var tomorrow = _timeProvider.GetVietnamToday().AddDays(1);

        // Case A: Create with quantity having > 4 decimal places returns 400
        var reqCreateExcessiveDecimals = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = tomorrow,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.CropSeasonId,
            CropSeasonStageId = env.CropSeasonStageId,
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 1.12345m }
            ]
        };
        var respCreate = await _client.PostAsJsonAsync("/api/care-tasks", reqCreateExcessiveDecimals);
        Assert.That(respCreate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probCreate = await respCreate.Content.ReadAsStringAsync();
        Assert.That(probCreate, Does.Contain(CareTaskValidationCodes.PlannedResourcesInvalidQuantity));

        // Case B: Details update with quantity having > 4 decimal places returns 400
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var reqUpdateExcessiveDecimals = new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion,
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 2.12345m }
            ]
        };
        var respUpdate = await _client.PutAsJsonAsync($"/api/care-tasks/{task.Id}/details", reqUpdateExcessiveDecimals);
        Assert.That(respUpdate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probUpdate = await respUpdate.Content.ReadAsStringAsync();
        Assert.That(probUpdate, Does.Contain(CareTaskValidationCodes.PlannedResourcesInvalidQuantity));
    }


    [Test]
    public async Task Reschedule_PersistedCycleVerification_AndExactDtoContract()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var originalExecutionDate = today.AddDays(2);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, originalExecutionDate);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            typeof(CareTask).GetProperty(nameof(CareTask.CycleIntervalDays))!.SetValue(dbTask, 14);
            await db.SaveChangesAsync();
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        var newDate = today.AddDays(7);
        var request = new RescheduleCareTaskRequest
        {
            NewExecutionDate = newDate,
            Reason = "Lùi lịch nhưng giữ chu kỳ",
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/reschedule", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(rawJson, Does.Not.Contain("cycleIntervalDays"), "Reschedule response DTO must not expose CycleIntervalDays per SPEC §4.");
            Assert.That(rawJson, Does.Contain("executionDate"));
            Assert.That(rawJson, Does.Contain("rowVersion"));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            Assert.That(dbTask.ExecutionDate, Is.EqualTo(newDate));
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(14), "Persisted CycleIntervalDays must be preserved across rescheduling.");

            var audit = await db.ChangeHistories
                .Where(h => h.EntityId == task.Id && h.Action == "Update" && h.ChangedFields == "ExecutionDate")
                .OrderByDescending(h => h.ChangedAt)
                .FirstOrDefaultAsync();
            Assert.That(audit, Is.Not.Null, "ChangeHistory must be persisted for CareTask reschedule.");
            Assert.Multiple(() =>
            {
                Assert.That(audit!.ChangedBy, Is.EqualTo(ownerId), "Audit ChangedBy must be JWT actor ID.");
                Assert.That(audit.ActorType, Is.EqualTo(ActorType.User), "Audit ActorType must be User.");
                Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty, "ClientIp must be recorded in dedicated ClientIp column.");
                Assert.That(audit.OldValues, Is.Not.Null.And.Not.Empty,
                    "ChangeHistory.OldValues must record previous ExecutionDate JSON before reschedule.");
                Assert.That(audit.NewValues, Is.Not.Null.And.Not.Empty,
                    "ChangeHistory.NewValues must record updated ExecutionDate JSON after reschedule.");
                Assert.That(audit.OldValues, Does.Not.Contain(audit.ClientIp!),
                    "ClientIp must not leak into OldValues JSON snapshot.");
                Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp!),
                    "ClientIp must not leak into NewValues JSON snapshot.");
            });

            using var oldDoc = JsonDocument.Parse(audit!.OldValues!);
            using var newDoc = JsonDocument.Parse(audit.NewValues!);
            Assert.Multiple(() =>
            {
                Assert.That(oldDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                    Is.EqualTo(originalExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                Assert.That(newDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                    Is.EqualTo(newDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            });
        }
    }

    // W6 - ChangeHistory Audit & ProblemDetails Verification

    [Test]
    public async Task Mutations_ChangeHistoryAudit_VerifiesActorIpAndJsonSerialization()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, _timeProvider.GetVietnamToday().AddDays(2));

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
            rowVersion = Convert.ToBase64String(dbTask.RowVersion);
        }

        const string complexNotes = "Audit note: \"quoted phrase\" \\ with backslash \n and a newline character";
        var request = new UpdateCareTaskNotesRequest
        {
            Notes = complexNotes,
            RowVersion = rowVersion
        };

        var response = await _client.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/notes", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await verifyDb.ChangeHistories
            .Where(h => h.EntityId == task.Id && h.Action == "Update" && h.ChangedFields != null && h.ChangedFields.Contains("Notes"))
            .OrderByDescending(h => h.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null, "ChangeHistory must be persisted for Update notes.");
        Assert.Multiple(() =>
        {
            Assert.That(audit!.ChangedBy, Is.EqualTo(ownerId), "Audit ChangedBy must be JWT actor ID.");
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User), "Audit ActorType must be User.");
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty, "ClientIp must be recorded in dedicated ClientIp column.");
            Assert.That(audit.NewValues, Does.Not.Contain(audit.ClientIp!), "ClientIp must not leak into NewValues JSON snapshot.");
            Assert.That(audit.OldValues ?? string.Empty, Does.Not.Contain(audit.ClientIp!), "ClientIp must not leak into OldValues JSON snapshot.");
        });

        // Verify JSON parse with quotes, backslashes, and newlines
        Assert.DoesNotThrow(() =>
        {
            using var doc = JsonDocument.Parse(audit!.NewValues!);
            var parsedNotes = doc.RootElement.GetProperty("Notes").GetString();
            Assert.That(parsedNotes, Is.EqualTo(complexNotes), "Escaped JSON in ChangeHistory must parse accurately.");
        });
    }

    [Test]
    public async Task Mutations_UnsupportedMediaType_Returns415ProblemDetails()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var content = new StringContent("raw-text-payload", System.Text.Encoding.UTF8, "text/plain");

        var response = await _client.PostAsync("/api/care-tasks", content);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("errorCode"));
            Assert.That(body, Does.Contain("traceId"));
        });
    }



    // Slice R3: Execution and Verification Integration Tests (IT-EXV-001..004, 009..014, 015C, 016..017)
}
