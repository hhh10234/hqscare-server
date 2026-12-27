using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
    public async Task IT_CTK_031_Cancel_ScheduledWithInvitationAndResources_ReleasesPoolPreservesCycleAndAudits()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        await SetRecurringOccurrenceWindowAsync(env, tomorrow);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled,
            CareTaskExecutionMethod.Worker, toolQuantity: 2m, materialQuantity: 3m,
            expectedCareId: env.RecurringExpectedCareId, cycleIntervalDays: 7, activateInvitation: true);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PostAsJsonAsync($"/api/care-tasks/{taskId}/cancel", new CancelCareTaskRequest
        {
            CancellationReason = "  Owner cancelled  ",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = (await resp.Content.ReadFromJsonAsync<CancelCareTaskResponse>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var tool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.ToolItemId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var audit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "Status,CancellationReason");

        Assert.Multiple(() =>
        {
            Assert.That(dto.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dto.CancellationReason, Is.EqualTo("Owner cancelled"));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(rv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));

            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.CancellationReason, Is.EqualTo("Owner cancelled"));
            Assert.That(dbTask.IsInvitationActive, Is.False);
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(7));
            Assert.That(dbTask.Resources.All(r => r.ReservedQuantity == 0m), Is.True);
            Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(0m));

            Assert.That(audit.Reason, Is.EqualTo("Owner cancelled"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task IT_CTK_032_Cancel_InProgressWithInvitationAndMaterial_ReleasesReservesAndPersistsAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, materialStock: 10m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.InProgress,
            CareTaskExecutionMethod.Worker, materialQuantity: 2m, activateInvitation: true);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PostAsJsonAsync($"/api/care-tasks/{taskId}/cancel", new CancelCareTaskRequest
        {
            CancellationReason = "Stop mid-execution",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == env.MaterialItemId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.IsInvitationActive, Is.False);
            Assert.That(dbTask.Resources.Single().ReservedQuantity, Is.EqualTo(0m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(audits.Any(a => a.Action == "Update" && a.ChangedFields == "Status,CancellationReason"), Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_034_Cancel_Terminal409Foreign404MaskingAndMultiResourcePrecommitFaultRollback()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);

        var compId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Completed);
        var verId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Verified);
        var cancId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Cancelled);
        var multiResTaskId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, tomorrow, CareTaskStatus.Scheduled,
            toolQuantity: 2m, materialQuantity: 3m);
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, tomorrow);

        var rvMap = new Dictionary<Guid, string>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [compId, verId, cancId, multiResTaskId];
            foreach (var row in await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync())
            {
                rvMap[row.Id] = Convert.ToBase64String(row.RowVersion);
            }
        }

        Guid[] terminalIds = [compId, verId, cancId];
        foreach (var tid in terminalIds)
        {
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{tid}/cancel",
                new CancelCareTaskRequest { CancellationReason = "Blocked", RowVersion = rvMap[tid] }),
                HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
        }

        var dummyRv = Convert.ToBase64String(_dummyTokenBytes);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{foreignId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Mask", RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Mask", RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        // Precommit fault during multi-resource cancel -> full atomic rollback
        _interceptor.ArmNextCommitFault();
        var faultResp = await _client.PostAsJsonAsync($"/api/care-tasks/{multiResTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Fault mid-cancel", RowVersion = rvMap[multiResTaskId] });
        await AssertProblemDetailsAsync(faultResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbMulti = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == multiResTaskId);
        var tool = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.ToolItemId);
        var mat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.MaterialItemId);
        var multiAuditsCount = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == multiResTaskId);
        Assert.Multiple(() =>
        {
            Assert.That(dbMulti.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(dbMulti.Resources.All(r => r.ReservedQuantity > 0m), Is.True);
            Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(mat.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(multiAuditsCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_CTK_035_Cancel_VsNotesBarrierRaceStaleTokenMalformedTokenRoleGuardsAndExpectedCareUntouched()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, materialStock: 10m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        await SetRecurringOccurrenceWindowAsync(env, tomorrow);
        var raceTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow,
            materialQuantity: 3m, expectedCareId: env.RecurringExpectedCareId);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string rv;
        DateOnly originalEcDate;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == raceTaskId)).RowVersion);
            originalEcDate = (await db.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == env.RecurringExpectedCareId)).ExpectedDate;
        }

        // Auth guards + malformed token
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Unauth", RowVersion = rv }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Admin", RowVersion = rv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Coop", RowVersion = rv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Bad rv", RowVersion = "bad!" }),
            "rowVersion", "CareTask.RowVersion.Invalid");

        // Race POST /cancel vs PATCH /notes
        var barrier = new RequestRaceBarrier();
        using (var raceFactory = CreateBarrierFactory(barrier))
        using (var c1 = CreateRaceClient(raceFactory, token))
        using (var c2 = CreateRaceClient(raceFactory, token))
        {
            var results = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
                    new CancelCareTaskRequest { CancellationReason = "Cancel wins or loses", RowVersion = rv }),
                c2.PatchAsJsonAsync($"/api/care-tasks/{raceTaskId}/notes",
                    new UpdateCareTaskNotesRequest { Notes = "Notes wins or loses", RowVersion = rv }));

            barrier.AssertBothArrived();
            Assert.That(results.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        // Stale token reuse
        await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{raceTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Stale", RowVersion = rv }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Linked ExpectedCare remains untouched
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ecAfter = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == env.RecurringExpectedCareId);
        Assert.That(ecAfter.ExpectedDate, Is.EqualTo(originalEcDate));
    }

    [Test]
    public async Task IT_CTK_036_Cancel_Blank500Vs501ReasonZeroResourceSuccessAndMutationErrorContracts()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var zeroResTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == zeroResTaskId)).RowVersion);
        }

        // 415 Unsupported Media Type + malformed JSON on Reschedule and Cancel
        using var plainContent1 = new StringContent("raw", Encoding.UTF8, "text/plain");
        using var plainContent2 = new StringContent("raw", Encoding.UTF8, "text/plain");
        await AssertProblemDetailsAsync(await _client.PatchAsync($"/api/care-tasks/{zeroResTaskId}/reschedule", plainContent1),
            HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        await AssertProblemDetailsAsync(await _client.PostAsync($"/api/care-tasks/{zeroResTaskId}/cancel", plainContent2),
            HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{zeroResTaskId}/reschedule", "{ invalid_json }", HttpMethod.Patch),
            string.Empty, "Common.InvalidJsonFormat");
        await AssertValidationProblemAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{zeroResTaskId}/cancel", "{ invalid_json }"),
            string.Empty, "Common.InvalidJsonFormat");

        // Blank -> Required, 501 -> TooLong, 500 -> 200 OK
        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "   ", RowVersion = rv }),
            "cancellationReason", "CareTask.CancellationReason.Required");

        await AssertValidationProblemAsync(await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = new string('C', 501), RowVersion = rv }),
            "cancellationReason", "CareTask.CancellationReason.TooLong");

        var reason500 = new string('C', 500);
        var okResp = await _client.PostAsJsonAsync($"/api/care-tasks/{zeroResTaskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = reason500, RowVersion = rv });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == zeroResTaskId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == zeroResTaskId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(dbTask.CancellationReason, Is.EqualTo(reason500));
            Assert.That(dbTask.Resources, Is.Empty);
            Assert.That(audits.Any(a => a.Action == "Update" && a.ChangedFields == "Status,CancellationReason"), Is.True);
        });
    }


    // Private Helpers & Test Infrastructure
}
