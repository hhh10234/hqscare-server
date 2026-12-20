using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    [Test]
    public async Task IT_CTK_020_UpdateDetails_ReconcilesNullPreserveReplacementDiffEmptyClearAndAudits()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(2),
            toolQuantity: 1m, materialQuantity: 3m);

        string rv0;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv0 = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // (a) PlannedResources = null preserves
        var respA = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Step A",
            Notes = "Note A",
            ExecutionMethod = CareTaskExecutionMethod.Worker,
            PlannedResources = null,
            RowVersion = rv0
        });
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv1 = (await respA.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(_jsonOptions))!.RowVersion;

        // (b) Replacement diff drops Tool and raises Material to 4m
        var respB = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Step B",
            Notes = "Note B",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }],
            RowVersion = rv1
        });
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv2 = (await respB.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(_jsonOptions))!.RowVersion;

        using (var midScope = _factory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var toolMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
            var matMid = await midDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
            Assert.That(toolMid.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(matMid.ReservedQuantity, Is.EqualTo(4m));
        }

        // (c) PlannedResources = [] clears all resources
        var respC = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Step C",
            Notes = "Note C",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [],
            RowVersion = rv2
        });
        Assert.That(respC.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rv3 = (await respC.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(_jsonOptions))!.RowVersion;

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await afterDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var matAfter = await afterDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var updateAudits = (await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Where(h => h.Action == "Update")
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(rv1, Is.Not.EqualTo(rv0));
            Assert.That(rv2, Is.Not.EqualTo(rv1));
            Assert.That(rv3, Is.Not.EqualTo(rv2));
            Assert.That(Convert.FromBase64String(rv3), Has.Length.EqualTo(8));
            Assert.That(dbTask.Resources, Is.Empty);
            Assert.That(matAfter.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(updateAudits, Has.Count.EqualTo(3));
            Assert.That(updateAudits.All(a =>
                a.ChangedFields == "WorkInstructions,Notes,ExecutionMethod,Resources" &&
                a.ChangedBy == ownerId &&
                !string.IsNullOrWhiteSpace(a.ClientIp)), Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_021_UpdateDetails_ConcurrencyRacesSharedPoolAndNonScheduledLocks_Return409()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var taskAlphaId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var taskBetaId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);
        var inProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress);

        string rvTask;
        string rvAlpha;
        string rvBeta;
        string rvInProgress;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rvTask = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
            rvAlpha = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskAlphaId)).RowVersion);
            rvBeta = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskBetaId)).RowVersion);
            rvInProgress = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId)).RowVersion);
        }

        // Both requests reach the transaction before the task's SQL application lock serializes them.
        var sameTaskBarrier = new RequestRaceBarrier();
        using (var raceFactory1 = CreateBarrierFactory(sameTaskBarrier, beforeTransaction: true))
        using (var c1 = CreateRaceClient(raceFactory1, token))
        using (var c2 = CreateRaceClient(raceFactory1, token))
        {
            var r12 = await Task.WhenAll(
                c1.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
                {
                    WorkInstructions = "Winner A",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvTask
                }),
                c2.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
                {
                    WorkInstructions = "Winner B",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvTask
                }));

            sameTaskBarrier.AssertBothArrived();
            Assert.That(r12.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            var loser = r12.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            await AssertProblemDetailsAsync(loser, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // Sequential stale token reuse
        var staleResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Stale",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rvTask
        });
        await AssertProblemDetailsAsync(staleResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Distinct task locks let both transactions read the shared inventory row before either saves.
        var sharedPoolBarrier = new RequestRaceBarrier();
        using (var raceFactory2 = CreateBarrierFactory(sharedPoolBarrier))
        using (var cA = CreateRaceClient(raceFactory2, token))
        using (var cB = CreateRaceClient(raceFactory2, token))
        {
            var poolRaces = await Task.WhenAll(
                cA.PutAsJsonAsync($"/api/care-tasks/{taskAlphaId}/details", new UpdateCareTaskDetailsRequest
                {
                    WorkInstructions = "Alpha",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvAlpha,
                    PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 4m }]
                }),
                cB.PutAsJsonAsync($"/api/care-tasks/{taskBetaId}/details", new UpdateCareTaskDetailsRequest
                {
                    WorkInstructions = "Beta",
                    ExecutionMethod = CareTaskExecutionMethod.Personal,
                    RowVersion = rvBeta,
                    PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 6m }]
                }));

            sharedPoolBarrier.AssertBothArrived();
            Assert.That(poolRaces.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(poolRaces.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // 3. InProgress -> 409 CareTask.DetailsLockedAfterStart
        var lockedResp = await _client.PutAsJsonAsync($"/api/care-tasks/{inProgressId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Locked",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rvInProgress
        });
        await AssertProblemDetailsAsync(lockedResp, HttpStatusCode.Conflict, "CareTask.DetailsLockedAfterStart");
    }

    [Test]
    public async Task IT_CTK_022_UpdateDetails_RoleGuards404Masking400ValidationMalformedRowVersionAndTypeMismatch()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow);
        var foreignTaskId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string rowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rowVersion = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var validReq = new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = "Auth probe",
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = rowVersion
        };

        // 401 & 403
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", validReq),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        // 404 Foreign & absent task; foreign & absent InventoryItemId
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{foreignTaskId}/details", validReq),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/details", validReq),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = envB.MaterialItemId, PlannedQuantity = 1m }],
            RowVersion = rowVersion
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");
        await AssertProblemDetailsAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1m }],
            RowVersion = rowVersion
        }), HttpStatusCode.NotFound, "InventoryItem.NotFound");

        // 400 Validation: malformed RowVersion, invalid ExecutionMethod, PlannedResources null/empty/zero/duplicate
        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = (CareTaskExecutionMethod)999,
            RowVersion = "bad!"
        }), "rowVersion", "CareTask.RowVersion.Invalid");

        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/details", $$"""
        {
            "executionMethod": "Personal",
            "plannedResources": [null],
            "rowVersion": "{{rowVersion}}"
        }
        """, HttpMethod.Put), "plannedResources[0]", "CareTask.PlannedResources.ElementRequired");

        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = Guid.Empty, PlannedQuantity = 0m }],
            RowVersion = rowVersion
        }), "plannedResources[0]", "CareTask.PlannedResources.ItemIdRequired");

        await AssertValidationProblemAsync(await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources =
            [
                new PlannedResourceInput { InventoryItemId = envA.MaterialItemId, PlannedQuantity = 1m },
                new PlannedResourceInput { InventoryItemId = envA.MaterialItemId, PlannedQuantity = 2m }
            ],
            RowVersion = rowVersion
        }), "plannedResources", "CareTask.PlannedResources.DuplicateItem");

        // Raw JSON model-binding type mismatch: plannedResources: "not-array"
        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/details", $$"""
        {
            "executionMethod": "Personal",
            "plannedResources": "not-array",
            "rowVersion": "{{rowVersion}}"
        }
        """, HttpMethod.Put), "plannedResources");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(rowVersion));
    }

    [Test]
    public async Task IT_CTK_023_UpdateNotes_ScheduledEscapedJsonAndInProgressClearWithAuditVerification()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var scheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled, notes: "Old");
        var inProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress, notes: "Keep first");

        string rvScheduled;
        string rvInProgress;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rvScheduled = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == scheduledId)).RowVersion);
            rvInProgress = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId)).RowVersion);
        }

        const string escapedNote = "Audit note: \"quoted\" \\ \n line";
        var respSched = await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = $"  {escapedNote}  ", RowVersion = rvScheduled });
        Assert.That(respSched.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoSched = (await respSched.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(_jsonOptions))!;

        var respClearNull = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequest { Notes = null, RowVersion = rvInProgress });
        Assert.That(respClearNull.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoClearNull = (await respClearNull.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(_jsonOptions))!;

        var respRestore = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Temp", RowVersion = dtoClearNull.RowVersion });
        var dtoRestore = (await respRestore.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(_jsonOptions))!;

        var respClearWs = await _client.PatchAsJsonAsync($"/api/care-tasks/{inProgressId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "   ", RowVersion = dtoRestore.RowVersion });
        Assert.That(respClearWs.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dtoClearWs = (await respClearWs.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbSched = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == scheduledId);
        var dbInProg = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == inProgressId);
        var schedAudit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == scheduledId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "Notes");

        Assert.Multiple(() =>
        {
            Assert.That(dtoSched.RowVersion, Is.Not.EqualTo(rvScheduled));
            Assert.That(Convert.FromBase64String(dtoSched.RowVersion), Has.Length.EqualTo(8));
            Assert.That(dbSched.Notes, Is.EqualTo(escapedNote));

            Assert.That(dtoClearNull.Notes, Is.Null);
            Assert.That(dtoClearWs.RowVersion, Is.Not.EqualTo(dtoRestore.RowVersion));
            Assert.That(dbInProg.Notes, Is.Null);

            Assert.That(schedAudit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(schedAudit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(schedAudit.ClientIp, Is.Not.Null.And.Not.Empty);
            Assert.That(schedAudit.NewValues, Does.Not.Contain(schedAudit.ClientIp!));
            Assert.That(schedAudit.OldValues, Does.Not.Contain(schedAudit.ClientIp!));

            using var oldDoc = JsonDocument.Parse(schedAudit.OldValues!);
            using var newDoc = JsonDocument.Parse(schedAudit.NewValues!);
            Assert.That(oldDoc.RootElement.GetProperty("Notes").GetString(), Is.EqualTo("Old"));
            Assert.That(newDoc.RootElement.GetProperty("Notes").GetString(), Is.EqualTo(escapedNote));
        });
    }

    [Test]
    public async Task IT_CTK_024_UpdateNotes_BlocksTerminalStatuses409StaleTokensAndForeign404Masking()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var completedId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Completed, notes: "Keep Comp");
        var verifiedId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Verified, notes: "Keep Ver");
        var cancelledId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Cancelled, notes: "Keep Canc");
        var scheduledId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled, notes: "Keep Sched");
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var rvById = new Dictionary<Guid, string>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [completedId, verifiedId, cancelledId, scheduledId];
            var rows = await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync();
            foreach (var r in rows)
            {
                rvById[r.Id] = Convert.ToBase64String(r.RowVersion);
            }
        }

        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "x", RowVersion = rvById[scheduledId] }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{completedId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Blocked", RowVersion = rvById[completedId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{verifiedId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Blocked", RowVersion = rvById[verifiedId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{cancelledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Blocked", RowVersion = rvById[cancelledId] }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");

        var staleToken = Convert.ToBase64String(_staleTokenBytes8);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Stale", RowVersion = staleToken }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{foreignId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Mask", RowVersion = staleToken }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Mask", RowVersion = staleToken }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{scheduledId}/notes",
            new UpdateCareTaskNotesRequest { Notes = new string('Z', 1001), RowVersion = rvById[scheduledId] }),
            "notes", "CareTask.Notes.TooLong");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] checkIds = [completedId, verifiedId, cancelledId, scheduledId];
        var refreshed = await verifyDb.CareTasks.AsNoTracking().Where(t => checkIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        Assert.Multiple(() =>
        {
            Assert.That(refreshed[completedId].Notes, Is.EqualTo("Keep Comp"));
            Assert.That(refreshed[verifiedId].Notes, Is.EqualTo("Keep Ver"));
            Assert.That(refreshed[cancelledId].Notes, Is.EqualTo("Keep Canc"));
            Assert.That(refreshed[scheduledId].Notes, Is.EqualTo("Keep Sched"));
        });
    }

    [Test]
    public async Task IT_CTK_025_DetailsAndNotes_EnforceExactTextLengthScaleAndEmptyRowVersionBoundaries()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(2));

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // Valid upper & precision boundaries: 2000, 1000, 0.0001m
        var validDetailsResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = new string('W', 2000),
            Notes = new string('N', 1000),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.0001m }],
            RowVersion = rv
        });
        Assert.That(validDetailsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        rv = (await validDetailsResp.Content.ReadFromJsonAsync<UpdateCareTaskDetailsResponse>(_jsonOptions))!.RowVersion;

        var validNotesResp = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/notes",
            new UpdateCareTaskNotesRequest { Notes = new string('M', 1000), RowVersion = rv });
        Assert.That(validNotesResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        rv = (await validNotesResp.Content.ReadFromJsonAsync<UpdateCareTaskNotesResponse>(_jsonOptions))!.RowVersion;

        // Invalid over-bounds: 2001, 1001, 0.00001m
        var overResp = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            WorkInstructions = new string('W', 2001),
            Notes = new string('N', 1001),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            PlannedResources = [new PlannedResourceInput { InventoryItemId = env.MaterialItemId, PlannedQuantity = 0.00001m }],
            RowVersion = rv
        });
        Assert.That(overResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var overDoc = JsonDocument.Parse(await overResp.Content.ReadAsStringAsync()))
        {
            var items = overDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.Multiple(() =>
            {
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.WorkInstructions.TooLong"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.Notes.TooLong"), Is.True);
                Assert.That(items.Any(e => e.GetProperty("code").GetString() == "CareTask.PlannedResources.InvalidQuantity"), Is.True);
            });
        }

        // Empty rowVersion = "" emits both Required and Invalid on PUT /details and PATCH /notes
        var emptyRvDetails = await _client.PutAsJsonAsync($"/api/care-tasks/{taskId}/details", new UpdateCareTaskDetailsRequest
        {
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            RowVersion = string.Empty
        });
        var emptyRvNotes = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/notes",
            new UpdateCareTaskNotesRequest { Notes = "Check", RowVersion = string.Empty });

        await AssertRowVersionRequiredAndInvalidAsync(emptyRvDetails);
        await AssertRowVersionRequiredAndInvalidAsync(emptyRvNotes);
    }
}
