using System.Globalization;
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
    public async Task IT_CTK_026_Reschedule_UpdatesDateOmitsCycleFromJsonPreservesDbCycleAndRecordsAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        var targetDate = today.AddDays(7);
        await _factory.Services.OpenDueWindowAsync(env.RecurringExpectedCareId!.Value, today, targetDate);
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2),
            expectedCareId: env.RecurringExpectedCareId, cycleIntervalDays: 14);

        string rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var resp = await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequest
        {
            NewExecutionDate = targetDate,
            Reason = "Adjusted for rain",
            RowVersion = rv
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await resp.Content.ReadAsStringAsync();
        var dto = JsonSerializer.Deserialize<RescheduleCareTaskResponse>(rawJson, _jsonOptions)!;
        using var jsonDoc = JsonDocument.Parse(rawJson);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var audit = (await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync())
            .Single(h => h.Action == "Update" && h.ChangedFields == "ExecutionDate");

        Assert.Multiple(() =>
        {
            Assert.That(dto.ExecutionDate, Is.EqualTo(targetDate));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(rv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(jsonDoc.RootElement.TryGetProperty("cycleIntervalDays", out _), Is.False,
                "Reschedule response JSON must not expose cycleIntervalDays.");

            Assert.That(dbTask.ExecutionDate, Is.EqualTo(targetDate));
            Assert.That(dbTask.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(audit.OldValues, Is.Not.Null.And.Not.Empty);
            using var oldDoc = JsonDocument.Parse(audit.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(audit.Reason, Is.EqualTo("Adjusted for rain"));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.ClientIp, Is.Not.Null.And.Not.Empty);
            using var newDoc = JsonDocument.Parse(audit.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(targetDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        });
    }

    [Test]
    public async Task IT_CTK_027_Reschedule_SameDayVietnamTodayWith500CharReasonSucceedsAnd501CharFails()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 11, 5));

        string rv;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        var vnToday = new DateOnly(2026, 11, 1);
        var resp500 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequest
        {
            NewExecutionDate = vnToday,
            Reason = new string('R', 500),
            RowVersion = rv
        });
        Assert.That(resp500.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rvAfter = (await resp500.Content.ReadFromJsonAsync<RescheduleCareTaskResponse>(_jsonOptions))!.RowVersion;

        var resp501 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequest
        {
            NewExecutionDate = vnToday,
            Reason = new string('R', 501),
            RowVersion = rvAfter
        });
        await AssertValidationProblemAsync(resp501, "reason", "CareTask.Reason.TooLong");
    }

    [Test]
    public async Task IT_CTK_028_Reschedule_PastNewExecutionDateIncludingVietnamMidnightBoundary_Returns400AndLeavesStateIntact()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 16, 59, 59, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 11, 5));

        string originalRv;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            originalRv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // At 16:59:59Z (2026-10-31 VN), 2026-10-30 is in the past
        var respPast1 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequest
        {
            NewExecutionDate = new DateOnly(2026, 10, 30),
            Reason = "Past",
            RowVersion = originalRv
        });
        await AssertProblemDetailsAsync(respPast1, HttpStatusCode.BadRequest, "CareTask.PastExecutionDateNotAllowed");

        // Advance 1s to 17:00:00Z (2026-11-01 VN) -> 2026-10-31 is now yesterday
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var respPast2 = await client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule", new RescheduleCareTaskRequest
        {
            NewExecutionDate = new DateOnly(2026, 10, 31),
            Reason = "Now yesterday in VN",
            RowVersion = originalRv
        });
        await AssertProblemDetailsAsync(respPast2, HttpStatusCode.BadRequest, "CareTask.PastExecutionDateNotAllowed");

        using var verifyScope = baseFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(dbTask.ExecutionDate, Is.EqualTo(new DateOnly(2026, 11, 5)));
            Assert.That(Convert.ToBase64String(dbTask.RowVersion), Is.EqualTo(originalRv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_CTK_029_Reschedule_NonScheduled409Foreign404MaskingAndPreservedInventoryAndExpectedCare()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, toolStock: 5, materialStock: 20m, seedSeason: true, applyCarePlan: true);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        await SetRecurringOccurrenceWindowAsync(envA, today.AddDays(2), toleranceDays: 6);

        await _factory.Services.OpenDueWindowAsync(envA.RecurringExpectedCareId!.Value, today, today.AddDays(8));
        var inProgId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.InProgress);
        var compId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Completed);
        var verId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Verified);
        var cancId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Cancelled);
        var schedWithResourcesId = await SeedRoutineTaskAsync(envA, CareTaskTargetScope.Zone, today.AddDays(2),
            CareTaskStatus.Scheduled, toolQuantity: 2m, materialQuantity: 4m,
            expectedCareId: envA.RecurringExpectedCareId, cycleIntervalDays: 14);
        var foreignId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, today.AddDays(2));

        var rvMap = new Dictionary<Guid, string>();
        DateOnly originalExpectedCareDate;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [inProgId, compId, verId, cancId, schedWithResourcesId];
            var rows = await db.CareTasks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync();
            foreach (var r in rows)
            {
                rvMap[r.Id] = Convert.ToBase64String(r.RowVersion);
            }

            originalExpectedCareDate = (await db.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == envA.RecurringExpectedCareId)).ExpectedDate;
        }

        Guid[] nonSchedIds = [inProgId, compId, verId, cancId];
        foreach (var blockedId in nonSchedIds)
        {
            await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{blockedId}/reschedule",
                new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(6), RowVersion = rvMap[blockedId] }),
                HttpStatusCode.Conflict, "CareTask.DetailsLockedAfterStart");
        }

        var dummyRv = Convert.ToBase64String(_dummyTokenBytes);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{foreignId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(6), RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{Guid.NewGuid()}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(6), RowVersion = dummyRv }),
            HttpStatusCode.NotFound, "CareTask.NotFound");

        // Rescheduling Scheduled task leaves reserved inventory & ExpectedCare.ExpectedDate intact
        var okResp = await _client.PatchAsJsonAsync($"/api/care-tasks/{schedWithResourcesId}/reschedule",
            new RescheduleCareTaskRequest
            {
                NewExecutionDate = today.AddDays(8),
                Reason = "Rain delay",
                RowVersion = rvMap[schedWithResourcesId]
            });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var toolAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.ToolItemId);
        var matAfter = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == envA.MaterialItemId);
        var ecAfter = await verifyDb.ExpectedCares.AsNoTracking().SingleAsync(ec => ec.Id == envA.RecurringExpectedCareId);

        Assert.Multiple(() =>
        {
            Assert.That(toolAfter.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(matAfter.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(ecAfter.ExpectedDate, Is.EqualTo(originalExpectedCareDate));
        });
    }

    [Test]
    public async Task IT_CTK_030_Reschedule_ConcurrencyBarrierStaleTokenValidationBindingAndRoleGuards()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();
        var taskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        string initialRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialRv = Convert.ToBase64String((await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).RowVersion);
        }

        // 401 & 403
        _client.DefaultRequestHeaders.Authorization = null;
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(4), RowVersion = initialRv }),
            HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Race both reschedules before saving.
        var barrier = new RequestRaceBarrier();
        using (var raceFactory = CreateBarrierFactory(barrier))
        using (var c1 = CreateRaceClient(raceFactory, token))
        using (var c2 = CreateRaceClient(raceFactory, token))
        {
            var results = await Task.WhenAll(
                c1.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
                    new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(5), RowVersion = initialRv }),
                c2.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
                    new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(6), RowVersion = initialRv }));

            barrier.AssertBothArrived();
            Assert.That(results.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            await AssertProblemDetailsAsync(results.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Stale token reuse -> 409
        await AssertProblemDetailsAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(7), RowVersion = initialRv }),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        // Empty/malformed rowVersion, default newExecutionDate, type mismatch newExecutionDate: []
        await AssertRowVersionRequiredAndInvalidAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(7), RowVersion = string.Empty }));

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = today.AddDays(7), RowVersion = "bad!" }),
            "rowVersion", "CareTask.RowVersion.Invalid");

        await AssertValidationProblemAsync(await _client.PatchAsJsonAsync($"/api/care-tasks/{taskId}/reschedule",
            new RescheduleCareTaskRequest { NewExecutionDate = default, RowVersion = initialRv }),
            "newExecutionDate", "CareTask.NewExecutionDate.Required");

        await AssertModelBindingTypeMismatchAsync(await PostRawJsonAsync(_client, $"/api/care-tasks/{taskId}/reschedule", $$"""
        {
            "newExecutionDate": [],
            "rowVersion": "{{initialRv}}"
        }
        """, HttpMethod.Patch), "newExecutionDate");
    }
}
