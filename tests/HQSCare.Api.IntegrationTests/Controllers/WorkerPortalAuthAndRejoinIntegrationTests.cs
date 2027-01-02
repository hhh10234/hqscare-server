using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// End-to-end integration tests for Worker Portal Slice 57A (O1-O7, W1-W5, security authority,
/// C2 60s fixed-window rate limits, StrictJson 16 KiB/duplicate/unknown field guards,
/// SQL outer coordinator/lock/commit ambiguity behavior, O4 SQL projection, concurrent cross-task joins,
/// and lifecycle invalidation). Mapped to Report-5.2_Integration-Test IDs IT-WPT-001..014,
/// IT-WPT-028..030, IT-WPT-034, and IT-WPT-043..044.
/// </summary>
[TestFixture]
public sealed class WorkerPortalAuthAndRejoinIntegrationTests
{
    private static readonly DateTimeOffset _baseUtc = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private FakeTimeProvider _timeProvider = null!;
    private PortalTestCoordinationHarness _harness = null!;
    private InMemoryPortalLoggerProvider _logProvider = null!;
    private CustomWebApplicationFactory _baseFactory = null!;
    private WebApplicationFactoryWithOverrides _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(_baseUtc);
        _harness = new PortalTestCoordinationHarness();
        _logProvider = new InMemoryPortalLoggerProvider();
        (_baseFactory, _factory) = CreateIsolatedFactory(_timeProvider, _harness, _logProvider);
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
        _logProvider.Dispose();
    }

    #region IT-WPT-001..005: Owner Invitations & Rejoin Decisions (O1-O6)

    [Test]
    public async Task IT_WPT_001_OwnerInvitation_Creates_Replays_Gets_And_EnforcesAuthTenancyAndHeaders()
    {
        var (_, _, _, _, ownerAlphaId, ownerAlphaToken, orchardId, taskId, initialRowVersion) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);
        var adminToken = await _client.GetAdminTokenAsync(_baseFactory);

        // Unauthenticated -> 401 Auth.Unauthorized
        _client.DefaultRequestHeaders.Authorization = null;
        var unauthPost = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = initialRowVersion });
        var unauthGet = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-invitation");

        await AssertProblemErrorAsync(unauthPost, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        await AssertProblemErrorAsync(unauthGet, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        // Wrong user role (CooperativeRepresentative) -> 403 Auth.Forbidden
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var wrongRolePost = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = initialRowVersion });
        await AssertProblemErrorAsync(wrongRolePost, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Foreign orchard owner -> 404 CareTask.NotFound
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        var foreignGet = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-invitation");
        var foreignPost = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = initialRowVersion });

        await AssertProblemErrorAsync(foreignGet, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        await AssertProblemErrorAsync(foreignPost, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        // O2 before creation -> 404 WorkerPortal.InvitationNotFound
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAlphaToken);
        var beforeGet = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-invitation");
        await AssertProblemErrorAsync(beforeGet, HttpStatusCode.NotFound, WorkerPortalErrors.InvitationNotFound.Code);

        // O1 first creation -> 201 Created
        var createResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = initialRowVersion });
        var createRaw = await createResp.Content.ReadAsStringAsync();
        var createdDto = JsonSerializer.Deserialize<WorkerInvitationResponse>(createRaw, TestJsonOptions.CaseInsensitive)!;

        AssertSecurityHeaders(createResp);
        Assert.Multiple(() =>
        {
            Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(createdDto.TaskId, Is.EqualTo(taskId));
            Assert.That(createdDto.Generation, Is.EqualTo(1));
            Assert.That(createdDto.InvitationActive, Is.True);
            Assert.That(createdDto.InvitationUrl, Does.Contain("token="));
            Assert.That(createdDto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(createdDto.RowVersion, Is.Not.EqualTo(initialRowVersion));
            Assert.That(createRaw, Does.Not.Contain("invitationTokenHash"));
            Assert.That(createRaw, Does.Not.Contain("invitationProtectedToken"));
            Assert.That(createRaw, Does.Not.Contain("createdAt"));
        });

        // O1 replay with updated rowVersion -> 200 OK without rotating generation
        var replayResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = createdDto.RowVersion });
        var replayDto = await replayResp.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(replayResp);
        Assert.Multiple(() =>
        {
            Assert.That(replayResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replayDto, Is.Not.Null);
            Assert.That(replayDto!.Generation, Is.EqualTo(1));
            Assert.That(replayDto.InvitationUrl, Is.EqualTo(createdDto.InvitationUrl));
            Assert.That(replayDto.InvitationActive, Is.True);
        });

        // O2 GET returns identical active invitation
        var getResp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-invitation");
        var getDto = await getResp.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(getResp);
        Assert.Multiple(() =>
        {
            Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(getDto, Is.Not.Null);
            Assert.That(getDto!.Generation, Is.EqualTo(1));
            Assert.That(getDto.InvitationUrl, Is.EqualTo(createdDto.InvitationUrl));
            Assert.That(getDto.InvitationActive, Is.True);
        });

        // Verify persisted SQL audit & security state without raw token leakage in audit snapshots
        var rawToken = ExtractRawToken(createdDto.InvitationUrl);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var state = await db.Set<WorkerTaskSecurityState>().AsNoTracking().SingleAsync(s => s.CareTaskId == taskId);
        var audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == taskId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dbTask.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(dbTask.IsInvitationActive, Is.True);
            Assert.That(dbTask.InvitationTokenHash, Is.Not.Null.And.Not.Empty);
            Assert.That(createRaw, Does.Not.Contain(dbTask.InvitationTokenHash!));
            Assert.That(state.InvitationGeneration, Is.EqualTo(1));
            Assert.That(state.IsClosed, Is.False);
            Assert.That(audits.Any(a => a.ActorType == ActorType.User && a.ChangedBy == ownerAlphaId), Is.True);
            Assert.That(audits.All(a => !(a.NewValues ?? string.Empty).Contains(rawToken, StringComparison.Ordinal)), Is.True,
                "Audit NewValues must never store raw invitation tokens.");
        });
    }

    [Test]
    public async Task IT_WPT_002_OwnerInvitation_RejectsPersonalAndCancelledTasks()
    {
        var (_, _, _, _, _, ownerToken, _, personalTaskId, personalRowVersion) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Personal);
        var (_, _, _, _, _, owner2Token, _, cancelledTaskId, cancelledRowVersion) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var personalResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{personalTaskId}/worker-invitation",
            new { rowVersion = personalRowVersion });
        await AssertProblemErrorAsync(personalResp, HttpStatusCode.Conflict, CareTaskErrors.InvitationNotAllowed.Code);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner2Token);
        using var cancelResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{cancelledTaskId}/cancel",
            new { cancellationReason = "Cancelled prior to invite", rowVersion = cancelledRowVersion });
        var diagnostics = cancelResp.StatusCode == HttpStatusCode.InternalServerError
            ? await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(cancelResp)
            : null;
        Assert.That(cancelResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), diagnostics);

        var latestCancelledRv = await GetLatestTaskRowVersionAsync(cancelledTaskId);
        var cancelledResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{cancelledTaskId}/worker-invitation",
            new { rowVersion = latestCancelledRv });
        await AssertProblemErrorAsync(cancelledResp, HttpStatusCode.Conflict, CareTaskErrors.InvitationNotAllowed.Code);
    }

    [Test]
    public async Task IT_WPT_003_OwnerInvitation_RevokeDeactivatesIdempotently_DetectsStaleRowVersion_AndRotatesGeneration()
    {
        var (_, _, _, _, ownerId, ownerToken, _, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var created = await CreateInvitationAsync(taskId, initialRv);
        var rawToken1 = ExtractRawToken(created.InvitationUrl);

        // Obtain WorkerJoin & WorkerRecovery sessions in Generation 1
        var bootstrap1 = await BootstrapAsync(rawToken1);
        var joinClient = _factory.CreateClient();
        joinClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootstrap1.AccessToken);
        var rejoinResp = await joinClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests",
            new { name = "Worker Revoke", phoneNumber = "0901112233" });
        Assert.That(rejoinResp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        var receipt1 = (await rejoinResp.Content.ReadFromJsonAsync<WorkerRecoveryReceiptResponse>(TestJsonOptions.CaseInsensitive))!;

        // Stale rowVersion on revoke -> 409 Common.ConcurrencyConflict
        var staleRv = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);
        var staleResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation/revoke",
            new { rowVersion = staleRv });
        await AssertProblemErrorAsync(staleResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // Valid revoke -> 200 OK
        var revokeResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation/revoke",
            new { rowVersion = created.RowVersion });
        var revokeDto = await revokeResp.Content.ReadFromJsonAsync<RevokeWorkerInvitationResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(revokeResp);
        Assert.Multiple(() =>
        {
            Assert.That(revokeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(revokeDto, Is.Not.Null);
            Assert.That(revokeDto!.TaskId, Is.EqualTo(taskId));
            Assert.That(revokeDto.InvitationActive, Is.False);
            Assert.That(revokeDto.RowVersion, Is.Not.EqualTo(created.RowVersion));
        });

        // Replay revoke with fresh rowVersion -> 200 OK idempotent
        var replayRevoke = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation/revoke",
            new { rowVersion = revokeDto!.RowVersion });
        var replayRevokeDto = await replayRevoke.Content.ReadFromJsonAsync<RevokeWorkerInvitationResponse>(TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(replayRevoke.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replayRevokeDto!.InvitationActive, Is.False);
        });

        // Revoked token bootstrap rejected uniformly; gen 1 WorkerJoin & WorkerRecovery tokens rejected
        var postRevokeBootstrap = await _client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = rawToken1 });
        await AssertProblemErrorAsync(postRevokeBootstrap, HttpStatusCode.Unauthorized, WorkerPortalErrors.InvitationRejected.Code);

        var postRevokeJoin = await joinClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Worker Revoke", phoneNumber = "0901112233" });
        await AssertProblemErrorAsync(postRevokeJoin, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        joinClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receipt1.AccessToken);
        var postRevokePoll = await joinClient.GetAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests/{receipt1.RequestId}");
        await AssertProblemErrorAsync(postRevokePoll, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        // Re-create invitation -> 201 Created with Generation = 2 and new URL
        var recreatedResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation",
            new { rowVersion = replayRevokeDto!.RowVersion });
        var recreatedDto = await recreatedResp.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive);

        Assert.Multiple(() =>
        {
            Assert.That(recreatedResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(recreatedDto!.Generation, Is.EqualTo(2));
            Assert.That(recreatedDto.InvitationActive, Is.True);
            Assert.That(recreatedDto.InvitationUrl, Is.Not.EqualTo(created.InvitationUrl));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == taskId).ToListAsync();
        Assert.That(audits.Count(a => a.ActorType == ActorType.User && a.ChangedBy == ownerId), Is.GreaterThanOrEqualTo(3));
    }

    [Test]
    public async Task IT_WPT_004_IT_WPT_005_OwnerApproveAndDenyRejoinRequests_EnforceTenancyConcurrencyAndAuditing()
    {
        var (_, _, _, _, ownerAlphaId, ownerAlphaToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (foreignOwnerToken, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAlphaToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        // Seed existing worker in Alpha orchard & another worker in a foreign orchard
        var foreignSeeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, foreignOwnerId);
        Guid alphaWorkerId;
        Guid foreignWorkerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var alphaWorker = Worker.Create(orchardId, "Nguyen Van Alpha", "0903001001", _baseUtc).Value;
            var foreignWorker = Worker.Create(foreignSeeded.OrchardId, "Foreign Worker", "0903001002", _baseUtc).Value;
            await db.Set<Worker>().AddRangeAsync(alphaWorker, foreignWorker);
            await db.SaveChangesAsync();
            alphaWorkerId = alphaWorker.Id;
            foreignWorkerId = foreignWorker.Id;
        }

        // Submit two explicit rejoin requests from distinct bootstrap tokens
        var boot1 = await BootstrapAsync(rawToken);
        var boot2 = await BootstrapAsync(rawToken);

        var r1 = await SubmitRejoinAsync(boot1.AccessToken, taskId, "Rejoin Approve", "0903001001");
        var r2 = await SubmitRejoinAsync(boot2.AccessToken, taskId, "Rejoin Deny", "0903001999");

        // O4 list requests to fetch RequestRowVersion & TaskRowVersion
        var queueResp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&pageSize=20");
        Assert.That(queueResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        AssertSecurityHeaders(queueResp);
        var queue = (await queueResp.Content.ReadFromJsonAsync<PaginatedList<WorkerRejoinRequestItemResponse>>(TestJsonOptions.CaseInsensitive))!;

        var item1 = queue.Items.Single(x => x.RequestId == r1.RequestId);
        var item2 = queue.Items.Single(x => x.RequestId == r2.RequestId);

        // Foreign orchard owner trying O5/O6 -> 404 CareTask.NotFound
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignOwnerToken);
        var foreignApprove = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r1.RequestId}/approve",
            new { requestRowVersion = item1.RequestRowVersion, taskRowVersion = item1.TaskRowVersion, selectedWorkerId = alphaWorkerId });
        var foreignDeny = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r2.RequestId}/deny",
            new { requestRowVersion = item2.RequestRowVersion, taskRowVersion = item2.TaskRowVersion });

        await AssertProblemErrorAsync(foreignApprove, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        await AssertProblemErrorAsync(foreignDeny, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        using (var deniedScope = _factory.Services.CreateScope())
        {
            var deniedDb = deniedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var requests = await deniedDb.Set<WorkerRejoinRequest>().AsNoTracking()
                .Where(row => row.Id == r1.RequestId || row.Id == r2.RequestId).ToListAsync();
            var ownerAudit = await deniedDb.ChangeHistories.AsNoTracking()
                .AnyAsync(history => (history.EntityId == r1.RequestId || history.EntityId == r2.RequestId)
                    && history.ActorType == ActorType.User);
            Assert.Multiple(() =>
            {
                Assert.That(requests.Select(row => row.State),
                    Is.EqualTo(new[] { WorkerRejoinRequestState.Pending, WorkerRejoinRequestState.Pending }));
                Assert.That(ownerAudit, Is.False);
            });
        }

        // Switch back to ownerAlpha
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAlphaToken);

        // O5 with foreign worker -> 404 Worker.NotFound
        var foreignWorkerResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r1.RequestId}/approve",
            new { requestRowVersion = item1.RequestRowVersion, taskRowVersion = item1.TaskRowVersion, selectedWorkerId = foreignWorkerId });
        await AssertProblemErrorAsync(foreignWorkerResp, HttpStatusCode.NotFound, WorkerErrors.NotFoundCode);

        // O5 with stale TaskRowVersion -> 409 Common.ConcurrencyConflict
        var staleRv = RowVersionHelper.ToBase64([7, 7, 7, 7, 7, 7, 7, 7]);
        var staleApprove = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r1.RequestId}/approve",
            new { requestRowVersion = item1.RequestRowVersion, taskRowVersion = staleRv, selectedWorkerId = alphaWorkerId });
        await AssertProblemErrorAsync(staleApprove, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // O5 approve -> 200 OK
        var approveResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r1.RequestId}/approve",
            new { requestRowVersion = item1.RequestRowVersion, taskRowVersion = item1.TaskRowVersion, selectedWorkerId = alphaWorkerId });
        var approveDto = await approveResp.Content.ReadFromJsonAsync<WorkerRejoinDecisionResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(approveResp);
        Assert.Multiple(() =>
        {
            Assert.That(approveResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(approveDto, Is.Not.Null);
            Assert.That(approveDto!.RequestId, Is.EqualTo(r1.RequestId));
            Assert.That(approveDto.Status, Is.EqualTo("Approved"));
        });

        // Second approve -> 409 WorkerPortal.RequestNotPending
        var secondApprove = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r1.RequestId}/approve",
            new { requestRowVersion = approveDto!.RequestRowVersion, taskRowVersion = approveDto.TaskRowVersion, selectedWorkerId = alphaWorkerId });
        await AssertProblemErrorAsync(secondApprove, HttpStatusCode.Conflict, WorkerPortalErrors.RequestNotPending.Code);

        // O6 unknown requestId -> 404 WorkerPortal.RequestNotFound
        var missingDeny = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{Guid.NewGuid()}/deny",
            new { requestRowVersion = item2.RequestRowVersion, taskRowVersion = approveDto.TaskRowVersion });
        await AssertProblemErrorAsync(missingDeny, HttpStatusCode.NotFound, WorkerPortalErrors.RequestNotFound.Code);

        // O6 deny -> 200 OK
        var denyResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{r2.RequestId}/deny",
            new { requestRowVersion = item2.RequestRowVersion, taskRowVersion = approveDto.TaskRowVersion });
        var denyDto = await denyResp.Content.ReadFromJsonAsync<WorkerRejoinDecisionResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(denyResp);
        Assert.Multiple(() =>
        {
            Assert.That(denyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(denyDto, Is.Not.Null);
            Assert.That(denyDto!.RequestId, Is.EqualTo(r2.RequestId));
            Assert.That(denyDto.Status, Is.EqualTo("Denied"));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbDenied = await verifyDb.Set<WorkerRejoinRequest>().AsNoTracking().SingleAsync(r => r.Id == r2.RequestId);
        var histories = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => (h.EntityId == r1.RequestId || h.EntityId == r2.RequestId) && h.ActorType == ActorType.User)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dbDenied.State, Is.EqualTo(WorkerRejoinRequestState.Denied));
            Assert.That(dbDenied.PiiDeleteDueAt, Is.EqualTo(dbDenied.EffectiveTerminalAt!.Value.AddDays(7)));
            Assert.That(histories.Any(h => h.EntityId == r1.RequestId && h.ChangedBy == ownerAlphaId), Is.True);
            Assert.That(histories.Any(h => h.EntityId == r2.RequestId && h.ChangedBy == ownerAlphaId), Is.True);
        });
    }

    [Test]
    public async Task RejoinDecision_WhenApproveAndDenyRace_CommitsOneDecisionWithReadBackVersions()
    {
        var (_, _, _, _, ownerId, ownerToken, orchardId, taskId, initialVersion) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialVersion);
        var worker = Worker.Create(orchardId, "Decision Worker", "0903001101", _baseUtc).Value;
        using (var writeScope = _factory.Services.CreateScope())
        {
            var write = writeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            write.Set<Worker>().Add(worker);
            await write.SaveChangesAsync();
        }

        var bootstrap = await BootstrapAsync(ExtractRawToken(invite.InvitationUrl));
        var pending = await SubmitRejoinAsync(bootstrap.AccessToken, taskId, "Decision Request", "0903001101");
        using var queueResponse = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&pageSize=20");
        Assert.That(queueResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var queue = (await queueResponse.Content.ReadFromJsonAsync<PaginatedList<WorkerRejoinRequestItemResponse>>(TestJsonOptions.CaseInsensitive))!;
        var item = queue.Items.Single(request => request.RequestId == pending.RequestId);
        var route = $"/api/care-tasks/{taskId}/worker-rejoin-requests/{pending.RequestId}";

        var approve = _client.PostAsJsonAsync($"{route}/approve",
            new { requestRowVersion = item.RequestRowVersion, taskRowVersion = item.TaskRowVersion, selectedWorkerId = worker.Id });
        var deny = _client.PostAsJsonAsync($"{route}/deny",
            new { requestRowVersion = item.RequestRowVersion, taskRowVersion = item.TaskRowVersion });
        await Task.WhenAll(approve, deny);
        using var approveResponse = await approve;
        using var denyResponse = await deny;
        HttpResponseMessage[] responses = [approveResponse, denyResponse];
        Assert.That(responses.Select(response => response.StatusCode),
            Is.EquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]));
        var winner = responses.Single(response => response.StatusCode == HttpStatusCode.OK);
        var loser = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        await AssertProblemErrorAsync(loser, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);
        var decision = (await winner.Content.ReadFromJsonAsync<WorkerRejoinDecisionResponse>(TestJsonOptions.CaseInsensitive))!;

        using var readScope = _factory.Services.CreateScope();
        var read = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await read.CareTasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
        var request = await read.Set<WorkerRejoinRequest>().AsNoTracking().SingleAsync(row => row.Id == pending.RequestId);
        var audits = await read.ChangeHistories.AsNoTracking()
            .Where(history => history.EntityId == pending.RequestId && history.ActorType == ActorType.User)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(decision.Status, Is.EqualTo(winner == approveResponse ? "Approved" : "Denied"));
            Assert.That(request.State.ToString(), Is.EqualTo(decision.Status));
            Assert.That(decision.RequestRowVersion, Is.EqualTo(RowVersionHelper.ToBase64(request.RowVersion)));
            Assert.That(decision.TaskRowVersion, Is.EqualTo(RowVersionHelper.ToBase64(task.RowVersion)));
            Assert.That(audits.Select(audit => audit.ChangedBy), Is.EqualTo(new[] { ownerId }));
        });
    }

    #endregion

    #region IT-WPT-006..007: Public Bootstrap & C2 Rate Limits

    [Test]
    public async Task IT_WPT_006_Bootstrap_PublicEndpoint_ExchangesValidTokenAndReturnsUniformInvitationRejected()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var validToken = ExtractRawToken(invite.InvitationUrl);

        _client.DefaultRequestHeaders.Authorization = null;
        var okResp = await _client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = validToken });
        var dto = await okResp.Content.ReadFromJsonAsync<WorkerBootstrapResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(okResp);
        Assert.Multiple(() =>
        {
            Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.TokenType, Is.EqualTo("Bearer"));
            Assert.That(dto.ExpiresAt, Is.EqualTo(_baseUtc.AddMinutes(5)));
            Assert.That(dto.AdmissionReceiptId, Is.Not.Null.And.Not.Empty);
            Assert.That(dto.AccessToken, Is.Not.Null.And.Not.Empty);
        });

        var jwt = new JwtSecurityTokenHandler { MapInboundClaims = false }.ReadJwtToken(dto!.AccessToken);
        Assert.Multiple(() =>
        {
            Assert.That(jwt.Claims.First(c => c.Type == "purpose").Value, Is.EqualTo("WorkerJoin"));
            Assert.That(jwt.Claims.Any(c => c.Type is "name" or "phoneNumber" or "email"), Is.False);
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var workerCount = await db.Set<Worker>().CountAsync(w => w.MemberOrchardId == orchardId);
            var taskWorkers = await db.Set<CareTaskWorker>().CountAsync(w => w.CareTaskId == taskId);
            var sessions = await db.Set<WorkerPortalSession>().Where(s => s.CareTaskId == taskId).ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(workerCount, Is.EqualTo(0), "Bootstrap must not create Worker records.");
                Assert.That(taskWorkers, Is.EqualTo(0), "Bootstrap must not attach CareTaskWorker.");
                Assert.That(sessions, Has.Count.EqualTo(1));
                Assert.That(sessions[0].Purpose, Is.EqualTo(WorkerPortalPurpose.WorkerJoin));
            });
        }

        // Uniform 401 WorkerPortal.InvitationRejected across invalid shape, unknown 43-char token, and revoked token
        var malformedShapeResp = await _client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = "short-token" });
        var unknown43Resp = await _client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = new string('A', 43) });

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var revokeResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-invitation/revoke",
            new { rowVersion = invite.RowVersion });
        Assert.That(revokeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        _client.DefaultRequestHeaders.Authorization = null;
        var revokedResp = await _client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = validToken });

        var detailMalformed = await AssertProblemErrorAsync(malformedShapeResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.InvitationRejected.Code);
        var detailUnknown = await AssertProblemErrorAsync(unknown43Resp, HttpStatusCode.Unauthorized, WorkerPortalErrors.InvitationRejected.Code);
        var detailRevoked = await AssertProblemErrorAsync(revokedResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.InvitationRejected.Code);

        Assert.Multiple(() =>
        {
            Assert.That(detailMalformed, Is.EqualTo(detailUnknown));
            Assert.That(detailUnknown, Is.EqualTo(detailRevoked));
        });

        // Malformed JSON -> 400 ProblemDetails
        using var badJsonContent = new StringContent("{ \"invitationToken\": ", Encoding.UTF8, "application/json");
        var badJsonResp = await _client.PostAsync("/api/worker-portal/bootstrap", badJsonContent);
        Assert.That(badJsonResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(badJsonResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task IT_WPT_007_Bootstrap_C2RateLimits_Enforces60PerIp_20PerInvitation_And200SharedBuckets()
    {
        // Seed 12 tasks + invitations so Bucket A (60/IP), Bucket B (20/invitation), and Bucket C (200/shared)
        // can be exercised independently at exact production C2 defaults.
        const int inviteCount = 12;
        var tokens = new List<string>(inviteCount);

        for (var i = 0; i < inviteCount; i++)
        {
            var (_, _, _, _, _, ownerToken, _, taskId, initialRv) =
                await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
            var inv = await CreateInvitationAsync(taskId, initialRv);
            tokens.Add(ExtractRawToken(inv.InvitationUrl));
        }

        _client.DefaultRequestHeaders.Authorization = null;

        // 1) Bucket B: 20 req / 60s / invitation digest
        const string ipForBucketB = "198.51.100.10";
        for (var i = 0; i < 20; i++)
        {
            var ok = await PostBootstrapWithIpAsync(tokens[0], ipForBucketB);
            Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Bucket B request #{i + 1} must succeed.");
        }

        var bucketBRejected = await PostBootstrapWithIpAsync(tokens[0], ipForBucketB);
        await AssertTooManyRequestsWithRetryAfterAsync(bucketBRejected);

        // Same IP on Invitation #2 still succeeds because Bucket B is per-invitation
        var otherInviteSameIp = await PostBootstrapWithIpAsync(tokens[1], ipForBucketB);
        Assert.That(otherInviteSameIp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2) Bucket A: 60 req / 60s / IP (rotate across 4 distinct invitations x 15 requests each)
        const string ipForBucketA = "198.51.100.20";
        for (var i = 0; i < 60; i++)
        {
            var tokenIndex = 2 + (i / 15); // tokens[2..5], each <= 15 (< 20/invitation)
            var ok = await PostBootstrapWithIpAsync(tokens[tokenIndex], ipForBucketA);
            Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Bucket A request #{i + 1} must succeed.");
        }

        var bucketARejected = await PostBootstrapWithIpAsync(tokens[6], ipForBucketA);
        await AssertTooManyRequestsWithRetryAfterAsync(bucketARejected);

        // Different IP still succeeds
        var otherIp = await PostBootstrapWithIpAsync(tokens[6], "198.51.100.21");
        Assert.That(otherIp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Advance FakeTimeProvider past 60s window -> Invitation #1 recovers
        _timeProvider.Advance(TimeSpan.FromSeconds(61));
        var recoveredAfterWindow = await PostBootstrapWithIpAsync(tokens[0], ipForBucketB);
        Assert.That(recoveredAfterWindow.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3) Bucket C: 200 req / 60s / shared bootstrap quota (start clean 60s window)
        _timeProvider.Advance(TimeSpan.FromSeconds(61));
        for (var i = 0; i < 200; i++)
        {
            var ip = $"198.51.101.{(i % 10) + 1}";       // 20 requests per IP (< 60/IP)
            var tokenIndex = i % 11;                      // <= 19 requests per invitation (< 20/inv)
            var ok = await PostBootstrapWithIpAsync(tokens[tokenIndex], ip);
            Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Bucket C shared request #{i + 1} must succeed.");
        }

        // 201st request from brand new IP & 12th invitation still hits 200/shared ceiling
        var bucketCRejected = await PostBootstrapWithIpAsync(tokens[11], "198.51.100.99");
        await AssertTooManyRequestsWithRetryAfterAsync(bucketCRejected);
    }

    #endregion

    #region IT-WPT-008..014 & O7: Join, Wire-01, Scheme/Purpose/Revocation, 2+1, Recovery & Redeem

    [Test]
    public async Task IT_WPT_008_IT_WPT_009_IT_WPT_010_JoinTask_EnforcesWire01_AuthSegregation_Replay_Collision_And2Plus1Quota()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (_, _, _, _, _, _, _, foreignTaskId, _) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        // WIRE-01: non-GUID route params return 400 Common.InvalidInputType, NOT 404
        var ownerBadGuid = await _client.GetAsync("/api/care-tasks/not-a-guid/worker-invitation");
        await AssertValidationProblemAsync(ownerBadGuid, HttpStatusCode.BadRequest, ApiErrorCodes.InvalidInputType);

        var bootJoin = await BootstrapAsync(rawToken);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootJoin.AccessToken);
        var workerBadGuid = await _client.PostAsJsonAsync(
            "/api/worker-portal/tasks/not-a-guid/join",
            new { name = "A", phoneNumber = "0901" });
        await AssertValidationProblemAsync(workerBadGuid, HttpStatusCode.BadRequest, ApiErrorCodes.InvalidInputType);

        // Unauthenticated / Owner JWT -> 401 Auth.Unauthorized
        _client.DefaultRequestHeaders.Authorization = null;
        var unauthJoin = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "A", phoneNumber = "0901" });
        await AssertProblemErrorAsync(unauthJoin, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var ownerJwtOnWorkerJoin = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "A", phoneNumber = "0901" });
        await AssertProblemErrorAsync(ownerJwtOnWorkerJoin, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        // Foreign taskId != claim taskId -> 404 CareTask.NotFound
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootJoin.AccessToken);
        var foreignTaskJoin = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{foreignTaskId}/join",
            new { name = "A", phoneNumber = "0901" });
        await AssertProblemErrorAsync(foreignTaskJoin, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        // Happy-path join -> 201 Created WorkerJoinSessionResponse + Worker + CareTaskWorker + ActorType.WorkerToken audit
        var joinResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "  Nguyen Van Joined  ", phoneNumber = "  0905123456  " });
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created),
            await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(joinResp));
        var sessionDto = await joinResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(joinResp);
        Assert.Multiple(() =>
        {
            Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(sessionDto, Is.Not.Null);
            Assert.That(sessionDto!.TaskId, Is.EqualTo(taskId));
            Assert.That(sessionDto.TokenType, Is.EqualTo("Bearer"));
            Assert.That(sessionDto.ExpiresAt, Is.EqualTo(_baseUtc.AddHours(8)));
        });

        // Replay same WorkerJoin token & trimmed (name, phone) -> 200 OK without extending 8h TTL
        _timeProvider.Advance(TimeSpan.FromMinutes(1));
        var replayJoinResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Nguyen Van Joined", phoneNumber = "0905123456" });
        var replaySessionDto = await replayJoinResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive);

        Assert.Multiple(() =>
        {
            Assert.That(replayJoinResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replaySessionDto!.AccessToken, Is.EqualTo(sessionDto!.AccessToken));
            Assert.That(replaySessionDto.ExpiresAt, Is.EqualTo(sessionDto.ExpiresAt));
        });

        // Different intent on same WorkerJoin sid -> 409 WorkerPortal.JoinIntentMismatch
        var mismatchJoinResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Other Name", phoneNumber = "0905123456" });
        await AssertProblemErrorAsync(mismatchJoinResp, HttpStatusCode.Conflict, WorkerPortalErrors.JoinIntentMismatch.Code);

        // Purpose segregation: WorkerTask JWT sent to /join -> 403 Auth.Forbidden
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionDto!.AccessToken);
        var workerTaskOnJoin = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "X", phoneNumber = "0901" });
        await AssertProblemErrorAsync(workerTaskOnJoin, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Phone collision -> 202 Accepted WorkerRecoveryReceiptResponse; master Worker PII untouched
        var bootCollision = await BootstrapAsync(rawToken);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootCollision.AccessToken);
        var collisionResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Attempt Override Name", phoneNumber = "0905123456" });
        var collisionReceipt = await collisionResp.Content.ReadFromJsonAsync<WorkerRecoveryReceiptResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(collisionResp);
        Assert.Multiple(() =>
        {
            Assert.That(collisionResp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(collisionReceipt, Is.Not.Null);
            Assert.That(collisionReceipt!.Status, Is.EqualTo("Pending"));
            Assert.That(collisionReceipt.ExpiresAt, Is.EqualTo(_baseUtc.AddMinutes(1).AddMinutes(15)));
        });

        // Fill second public slot so both 2 public slots are occupied
        var bootPublic2 = await BootstrapAsync(rawToken);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootPublic2.AccessToken);
        var pub2Resp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests",
            new { name = "Public 2", phoneNumber = "0905123456" });
        Assert.That(pub2Resp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        // 3rd public caller cannot take the 1 OwnerReserved slot -> 429 Common.TooManyRequests + Retry-After
        var bootPublic3 = await BootstrapAsync(rawToken);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootPublic3.AccessToken);
        var pub3JoinBlocked = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Public 3", phoneNumber = "0905123456" });
        await AssertTooManyRequestsWithRetryAfterAsync(pub3JoinBlocked);

        // Revoked SQL WorkerJoin session rejected with 401 WorkerPortal.CredentialRejected
        var bootToRevoke = await BootstrapAsync(rawToken);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var sidClaim = new JwtSecurityTokenHandler { MapInboundClaims = false }
                .ReadJwtToken(bootToRevoke.AccessToken).Claims.First(c => c.Type == "sid").Value;
            var sid = Guid.Parse(sidClaim);
            var dbSession = await db.Set<WorkerPortalSession>().SingleAsync(s => s.Id == sid);
            dbSession.Revoke(_timeProvider.GetUtcNow(), "TestSQLRevoke");
            await db.SaveChangesAsync();

            var dbWorker = await db.Set<Worker>().AsNoTracking().SingleAsync(w => w.MemberOrchardId == orchardId);
            var workerAudit = await db.ChangeHistories.AsNoTracking()
                .AnyAsync(h => h.ActorType == ActorType.WorkerToken && h.ChangedBy == null);

            Assert.Multiple(() =>
            {
                Assert.That(dbWorker.Name, Is.EqualTo("Nguyen Van Joined"));
                Assert.That(dbWorker.PhoneNumber, Is.EqualTo("0905123456"));
                Assert.That(workerAudit, Is.True);
            });
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootToRevoke.AccessToken);
        var revokedSqlSessionResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Revoked", phoneNumber = "0909" });
        await AssertProblemErrorAsync(revokedSqlSessionResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
    }

    [Test]
    public async Task IT_WPT_011_IT_WPT_012_IT_WPT_013_IT_WPT_014_O7_ReservationAndFullRecoveryRedeemFlow()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        Guid existingWorkerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var worker = Worker.Create(orchardId, "Worker Reserved", "0907771111", _baseUtc).Value;
            db.Set<Worker>().Add(worker);
            await db.SaveChangesAsync();
            existingWorkerId = worker.Id;
        }

        // Saturate 2 Public recovery seats
        var bootPub1 = await BootstrapAsync(rawToken);
        var bootPub2 = await BootstrapAsync(rawToken);
        await SubmitRejoinAsync(bootPub1.AccessToken, taskId, "Pub 1", "0907771111");
        var deniedReceipt = await SubmitRejoinAsync(bootPub2.AccessToken, taskId, "Pub 2", "0907772222");

        // Owner O7 reserve unknown receipt -> 409 WorkerPortal.AdmissionReceiptUnavailable
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var currentTaskRv = await GetLatestTaskRowVersionAsync(taskId);
        var missingReserve = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-admission-reservations",
            new { admissionReceiptId = "non-existent-receipt", taskRowVersion = currentTaskRv });
        await AssertProblemErrorAsync(missingReserve, HttpStatusCode.Conflict, WorkerPortalErrors.AdmissionReceiptUnavailable.Code);

        // Bootstrap two additional sessions for O7 tests
        var bootReserved = await BootstrapAsync(rawToken);
        var bootOther = await BootstrapAsync(rawToken);

        // O7 reserve bootReserved -> 200 OK + replay
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var reserveResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-admission-reservations",
            new { admissionReceiptId = bootReserved.AdmissionReceiptId, taskRowVersion = currentTaskRv });
        var reserveDto = await reserveResp.Content.ReadFromJsonAsync<WorkerRejoinAdmissionReservationResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(reserveResp);
        Assert.Multiple(() =>
        {
            Assert.That(reserveResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(reserveDto, Is.Not.Null);
            Assert.That(reserveDto!.AdmissionReceiptId, Is.EqualTo(bootReserved.AdmissionReceiptId));
            Assert.That(reserveDto.Status, Is.EqualTo("Reserved"));
            Assert.That(reserveDto.ExpiresAt, Is.LessThanOrEqualTo(bootReserved.ExpiresAt));
        });

        var reserveReplay = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-admission-reservations",
            new { admissionReceiptId = bootReserved.AdmissionReceiptId, taskRowVersion = reserveDto!.TaskRowVersion });
        var reserveReplayDto = await reserveReplay.Content.ReadFromJsonAsync<WorkerRejoinAdmissionReservationResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(reserveReplayDto!.ReservationId, Is.EqualTo(reserveDto.ReservationId));

        // 2nd receipt while 1 OwnerReserved seat occupied -> 409 WorkerPortal.AdmissionSeatBusy
        var busyResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-admission-reservations",
            new { admissionReceiptId = bootOther.AdmissionReceiptId, taskRowVersion = reserveReplayDto.TaskRowVersion });
        await AssertProblemErrorAsync(busyResp, HttpStatusCode.Conflict, WorkerPortalErrors.AdmissionSeatBusy.Code);

        // Reserved bootstrap caller calling W2 /join -> 409 WorkerPortal.AdmissionRequiresExplicitRejoin
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootReserved.AccessToken);
        var joinBlocked = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Worker Reserved", phoneNumber = "0907771111" });
        await AssertProblemErrorAsync(joinBlocked, HttpStatusCode.Conflict, WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code);

        // Reserved bootstrap caller calling W3 /rejoin-requests succeeds even though 2 Public slots are full!
        var reservedReceipt = await SubmitRejoinAsync(bootReserved.AccessToken, taskId, "Worker Reserved", "0907771111");

        // W4 poll with WorkerJoin -> 403 Auth.Forbidden
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootOther.AccessToken);
        var wrongPurposePoll = await _client.GetAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}");
        await AssertProblemErrorAsync(wrongPurposePoll, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // W4 poll with WorkerRecovery after 3 minutes -> 200 OK without extending 15m TTL
        _timeProvider.Advance(TimeSpan.FromMinutes(3));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reservedReceipt.AccessToken);
        var pollResp = await _client.GetAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}");
        var pollDto = await pollResp.Content.ReadFromJsonAsync<WorkerRejoinStatusResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(pollResp);
        Assert.Multiple(() =>
        {
            Assert.That(pollResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pollDto!.RequestId, Is.EqualTo(reservedReceipt.RequestId));
            Assert.That(pollDto.Status, Is.EqualTo("Pending"));
            Assert.That(pollDto.ExpiresAt, Is.EqualTo(reservedReceipt.ExpiresAt));
        });

        // W5 redeem while Pending -> 409 WorkerPortal.RejoinNotReady; non-empty body -> 400 WorkerPortal.Body.NotAllowed
        var bodyRejectedResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}/redeem",
            new { });
        await AssertValidationProblemAsync(bodyRejectedResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.BodyNotAllowed);

        var pendingRedeem = await PostEmptyAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}/redeem");
        await AssertProblemErrorAsync(pendingRedeem, HttpStatusCode.Conflict, WorkerPortalErrors.RejoinNotReady.Code);

        // Owner O6 deny deniedReceipt, then W5 redeem -> 409 WorkerPortal.RejoinDenied
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var qResp = await _client.GetFromJsonAsync<PaginatedList<WorkerRejoinRequestItemResponse>>(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&pageSize=20",
            TestJsonOptions.CaseInsensitive);
        var qDenied = qResp!.Items.Single(x => x.RequestId == deniedReceipt.RequestId);
        var qReserved = qResp.Items.Single(x => x.RequestId == reservedReceipt.RequestId);
        Assert.That(qReserved.SeatClass, Is.EqualTo("OwnerReserved"));

        var denyResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{deniedReceipt.RequestId}/deny",
            new { requestRowVersion = qDenied.RequestRowVersion, taskRowVersion = qDenied.TaskRowVersion });
        var denyDto = await denyResp.Content.ReadFromJsonAsync<WorkerRejoinDecisionResponse>(TestJsonOptions.CaseInsensitive);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", deniedReceipt.AccessToken);
        var deniedRedeem = await PostEmptyAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{deniedReceipt.RequestId}/redeem");
        await AssertProblemErrorAsync(deniedRedeem, HttpStatusCode.Conflict, WorkerPortalErrors.RejoinDenied.Code);

        // Owner O5 approve reservedReceipt -> W5 empty redeem -> 201 Created WorkerTask 8h + replay 200 OK
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var approveResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{reservedReceipt.RequestId}/approve",
            new { requestRowVersion = qReserved.RequestRowVersion, taskRowVersion = denyDto!.TaskRowVersion, selectedWorkerId = existingWorkerId });
        Assert.That(approveResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reservedReceipt.AccessToken);
        var redeemResp = await PostEmptyAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}/redeem");
        var redeemedDto = await redeemResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(redeemResp);
        Assert.Multiple(() =>
        {
            Assert.That(redeemResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(redeemedDto, Is.Not.Null);
            Assert.That(redeemedDto!.WorkerId, Is.EqualTo(existingWorkerId));
            Assert.That(redeemedDto.ExpiresAt, Is.EqualTo(_timeProvider.GetUtcNow().AddHours(8)));
        });

        _timeProvider.Advance(TimeSpan.FromMinutes(2));
        var redeemReplay = await PostEmptyAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{reservedReceipt.RequestId}/redeem");
        var replayDto = await redeemReplay.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive);

        Assert.Multiple(() =>
        {
            Assert.That(redeemReplay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replayDto!.AccessToken, Is.EqualTo(redeemedDto!.AccessToken));
            Assert.That(replayDto.ExpiresAt, Is.EqualTo(redeemedDto.ExpiresAt));
        });
    }

    #endregion

    #region StrictJson (WIRE-03): 16 KiB Cap, DuplicateField, UnknownField (Body & Query)

    [Test]
    public async Task StrictJson_Wire03_RejectsOversized16KiB_DuplicateFields_UnknownBodyAndQueryFields_AndDeepNesting()
    {
        var (_, _, _, _, _, ownerToken, _, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var validToken = ExtractRawToken(invite.InvitationUrl);

        // 1) Duplicate JSON property -> 400 WorkerPortal.DuplicateField without echoing secret value
        _client.DefaultRequestHeaders.Authorization = null;
        const string dupSecret = "super-secret-duplicate-token-val";
        using var dupContent = new StringContent(
            $"{{\"invitationToken\":\"{dupSecret}\",\"invitationToken\":\"{dupSecret}\"}}",
            Encoding.UTF8,
            "application/json");
        var dupResp = await _client.PostAsync("/api/worker-portal/bootstrap", dupContent);
        await AssertValidationProblemAsync(dupResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.DuplicateField, dupSecret);

        // 2) Unknown JSON body property -> 400 WorkerPortal.UnknownField without echoing secret value
        const string unknownSecret = "secret-unknown-body-payload";
        using var unknownContent = new StringContent(
            $"{{\"invitationToken\":\"{validToken}\",\"extraField\":\"{unknownSecret}\"}}",
            Encoding.UTF8,
            "application/json");
        var unknownBodyResp = await _client.PostAsync("/api/worker-portal/bootstrap", unknownContent);
        await AssertValidationProblemAsync(unknownBodyResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.UnknownField, unknownSecret);

        // 3) Body > 16 KiB (16 * 1024 = 16,384 bytes) -> 413/400 ProblemDetails
        var oversizedPad = new string('x', 16_450);
        using var largeContent = new StringContent(
            $"{{\"invitationToken\":\"{oversizedPad}\"}}",
            Encoding.UTF8,
            "application/json");
        var largeResp = await _client.PostAsync("/api/worker-portal/bootstrap", largeContent);
        var largeBody = await largeResp.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(largeResp.StatusCode, Is.AnyOf(HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.BadRequest));
            Assert.That(largeResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(largeBody, Does.Contain("traceId"));
        });

        // 4) Depth > 16 nested JSON -> 400 ProblemDetails
        var deepJson = string.Concat(Enumerable.Repeat("{\"a\":", 18)) + "1" + new string('}', 18);
        using var deepContent = new StringContent(deepJson, Encoding.UTF8, "application/json");
        var deepResp = await _client.PostAsync("/api/worker-portal/bootstrap", deepContent);
        Assert.That(deepResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(deepResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        // 5) Unknown query parameters on Owner & Worker GET endpoints -> 400 WorkerPortal.UnknownField
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var o2QueryResp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-invitation?unexpected=1");
        var o4QueryResp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&bogus=2");
        await AssertValidationProblemAsync(o2QueryResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.UnknownField);
        await AssertValidationProblemAsync(o4QueryResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.UnknownField);

        var boot = await BootstrapAsync(validToken);
        var receipt = await SubmitRejoinAsync(boot.AccessToken, taskId, "Query Check", "0908889999");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", receipt.AccessToken);
        var w4QueryResp = await _client.GetAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests/{receipt.RequestId}?extraQuery=1");
        await AssertValidationProblemAsync(w4QueryResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.UnknownField);
    }

    #endregion

    #region IT-WPT-028..030, IT-WPT-034, IT-WPT-043..044: SQL Coordinator, Lock Ordering, Projection, Concurrency & Lifecycle

    [Test]
    public async Task IT_WPT_028_SqlOuterCoordinator_RollsBackAtomicallyOnAuditWriteFailure()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        var boot = await BootstrapAsync(rawToken);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", boot.AccessToken);

        // Inject failure at ChangeHistory write inside outer SQL coordinator transaction
        _harness.ThrowOnNextAuditAdd = true;

        var failedJoin = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Rollback Worker", phoneNumber = "0906111222" });
        Assert.That(failedJoin.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var workerCount = await db.Set<Worker>().CountAsync(w => w.MemberOrchardId == orchardId);
        var attachedCount = await db.Set<CareTaskWorker>().CountAsync(w => w.CareTaskId == taskId);
        var taskSessions = await db.Set<WorkerPortalSession>()
            .CountAsync(s => s.CareTaskId == taskId && s.Purpose == WorkerPortalPurpose.WorkerTask);
        var taskIdText = taskId.ToString();
        var workerAudits = await db.ChangeHistories
            .CountAsync(h => h.ActorType == ActorType.WorkerToken
                && h.NewValues != null
                && h.NewValues.Contains(taskIdText));

        Assert.Multiple(() =>
        {
            Assert.That(workerCount, Is.EqualTo(0), "Rollback must prevent orphan Worker insertion.");
            Assert.That(attachedCount, Is.EqualTo(0), "Rollback must prevent orphan CareTaskWorker attachment.");
            Assert.That(taskSessions, Is.EqualTo(0), "Rollback must prevent orphan WorkerTask session.");
            Assert.That(workerAudits, Is.EqualTo(0), "Rollback must prevent orphan ChangeHistory.");
        });
    }

    [Test]
    public async Task IT_WPT_029_SqlLockCoordinator_EnforcesLockOrderAndMapsAppLockTimeoutTo503CoordinationUnavailable()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        // 1) Inject sp_getapplock -1 timeout -> 503 WorkerPortal.CoordinationUnavailable + Retry-After: 5
        var bootTimeout = await BootstrapAsync(rawToken);
        _harness.ResetObservations();
        _harness.NextAppLockReturnCodes.Enqueue(-1);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootTimeout.AccessToken);
        var timeoutResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Timeout Worker", phoneNumber = "0906333444" });
        await AssertProblemErrorAsync(timeoutResp, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.CoordinationUnavailable.Code);

        Assert.Multiple(() =>
        {
            Assert.That(timeoutResp.Headers.TryGetValues("Retry-After", out var retryAfter), Is.True);
            Assert.That(retryAfter!.Single(), Is.EqualTo("5"));
            Assert.That(_harness.TotalAppLockAcquireCalls, Is.EqualTo(1), "Must fail closed without automatic retry on -1 timeout.");
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Set<Worker>().CountAsync(w => w.MemberOrchardId == orchardId), Is.EqualTo(0));
        }

        // 2) Normal W2 /join must acquire CareTask_Security_{taskId} BEFORE WorkerRegistry_{orchardId}
        var bootOk = await BootstrapAsync(rawToken);
        _harness.ResetObservations();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootOk.AccessToken);

        var okResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "LockOrder Worker", phoneNumber = "0906333444" });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        Assert.Multiple(() =>
        {
            Assert.That(_harness.AcquiredLockResources, Has.Count.EqualTo(2));
            Assert.That(MatchesLockResource(_harness.AcquiredLockResources[0], "CareTask_Security_", taskId), Is.True,
                $"Expected CareTask_Security lock for {taskId}, actual: {_harness.AcquiredLockResources[0]}");
            Assert.That(MatchesLockResource(_harness.AcquiredLockResources[1], "WorkerRegistry_", orchardId), Is.True,
                $"Expected WorkerRegistry lock for {orchardId}, actual: {_harness.AcquiredLockResources[1]}");
        });
    }

    [Test]
    public async Task IT_WPT_030_SqlCoordinator_CommitUnknownReturns503CommitAmbiguous_AndIsolatesPreCommitState()
    {
        var (_, _, _, _, _, ownerToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, initialRv);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        // Case A: CommitAsync throws -> 503 WorkerPortal.CommitAmbiguous without retry or unsafe log leak
        var bootFault = await BootstrapAsync(rawToken);
        _harness.ResetObservations();
        _harness.ThrowOnNextCommit = true;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootFault.AccessToken);
        var ambiguousResp = await _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Secret Ambiguous Worker", phoneNumber = "0906555666" });
        await AssertProblemErrorAsync(ambiguousResp, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.CommitAmbiguous.Code);

        Assert.Multiple(() =>
        {
            Assert.That(_harness.CommitCallCount, Is.EqualTo(1), "CommitUnknown must never auto-retry blindly.");
            Assert.That(_logProvider.Messages.All(m =>
                !m.Contains("Secret Ambiguous Worker", StringComparison.Ordinal) &&
                !m.Contains("0906555666", StringComparison.Ordinal) &&
                !m.Contains("Server=", StringComparison.OrdinalIgnoreCase)), Is.True);
        });

        // Case B: Pause right before CommitAsync completes -> external DB observer sees 0 rows until commit resolves
        var bootPause = await BootstrapAsync(rawToken);
        _harness.ResetObservations();
        var enteredCommitGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCommitGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.BeforeCommitAsyncHook = async ct =>
        {
            enteredCommitGate.TrySetResult();
            await releaseCommitGate.Task.WaitAsync(ct);
        };

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootPause.AccessToken);
        var joinTask = _client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Committed Observer Worker", phoneNumber = "0906555777" });

        try
        {
            await enteredCommitGate.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var midScope = _factory.Services.CreateScope();
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // The fixture observer needs the last committed view while the request owns write locks.
            await using var observation = await midDb.Database.BeginTransactionAsync(System.Data.IsolationLevel.Snapshot);
            var visibleBeforeCommit = await midDb.Set<Worker>().AsNoTracking().CountAsync(w => w.MemberOrchardId == orchardId);
            Assert.That(visibleBeforeCommit, Is.EqualTo(0), "Uncommitted state must not be visible externally before CommitAsync.");
        }
        finally
        {
            releaseCommitGate.TrySetResult();
        }

        var joinResp = await joinTask;
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using (var afterScope = _factory.Services.CreateScope())
        {
            var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var visibleAfterCommit = await afterDb.Set<Worker>().AsNoTracking().CountAsync(w => w.MemberOrchardId == orchardId);
            Assert.That(visibleAfterCommit, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task IT_WPT_034_GetOwnerRejoinRequests_SqlProjectionFiltersTerminalExpiredInvalidatedAndOrdersDeterministically()
    {
        var (_, _, _, _, ownerAlphaId, ownerAlphaToken, orchardId, taskId, initialRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAlphaToken);
        await CreateInvitationAsync(taskId, initialRv);

        var idLowTie = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var idHighTie = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var idLatest = Guid.Parse("33333333-3333-3333-3333-333333333333");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var state = await db.Set<WorkerTaskSecurityState>().AsNoTracking().SingleAsync(s => s.CareTaskId == taskId);
            var epoch = state.RestoreEpoch;
            var seededWorker = Worker.Create(orchardId, "Alpha Existing", "0900001122", _baseUtc).Value;
            db.Set<Worker>().Add(seededWorker);
            await db.SaveChangesAsync();

            var reqLatest = WorkerRejoinRequest.Create(
                idLatest, taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.OwnerReserved, null,
                "Le C", "0903", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-1), _baseUtc.AddMinutes(14));
            reqLatest.Approve(seededWorker.Id, ownerAlphaId, _baseUtc);

            var reqTieA = WorkerRejoinRequest.Create(
                idLowTie, taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "Nguyen A", "0901", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-5), _baseUtc.AddMinutes(10));
            var reqTieB = WorkerRejoinRequest.Create(
                idHighTie, taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "Tran B", "0902", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-5), _baseUtc.AddMinutes(10));

            var denied = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "Denied", "0991", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));
            denied.Deny(ownerAlphaId, _baseUtc);

            var redeemed = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "Redeemed", "0992", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));
            redeemed.Approve(seededWorker.Id, ownerAlphaId, _baseUtc);
            redeemed.Redeem(Guid.NewGuid(), _baseUtc);

            var explicitExpired = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "ExplicitExpired", "0993", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));
            explicitExpired.MarkExpired(_baseUtc);

            var timeExpired = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "TimeExpired", "0994", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-15), _baseUtc);

            var invalidated = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "Invalidated", "0995", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));
            invalidated.Invalidate(_baseUtc);

            var wrongGen = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 99, epoch, Guid.NewGuid(), WorkerSeatClass.Public, null,
                "WrongGen", "0996", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));

            var wrongEpoch = WorkerRejoinRequest.Create(
                Guid.NewGuid(), taskId, 1, "old-epoch", Guid.NewGuid(), WorkerSeatClass.Public, null,
                "WrongEpoch", "0997", "rk", Guid.NewGuid(), _baseUtc.AddMinutes(-2), _baseUtc.AddMinutes(13));

            await db.Set<WorkerRejoinRequest>().AddRangeAsync(
                reqTieB, reqLatest, reqTieA, denied, redeemed, explicitExpired, timeExpired, invalidated, wrongGen, wrongEpoch);
            await db.SaveChangesAsync();
        }

        // Foreign owner -> 404 CareTask.NotFound
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        var foreignResp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&pageSize=20");
        await AssertProblemErrorAsync(foreignResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        // Authorized owner gets strictly the 3 active entries ordered (CreatedAt DESC, RequestId ASC)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAlphaToken);
        var resp = await _client.GetAsync($"/api/care-tasks/{taskId}/worker-rejoin-requests?pageNumber=1&pageSize=20");
        var page = await resp.Content.ReadFromJsonAsync<PaginatedList<WorkerRejoinRequestItemResponse>>(TestJsonOptions.CaseInsensitive);
        var latestRv = await GetLatestTaskRowVersionAsync(taskId);

        AssertSecurityHeaders(resp);
        Assert.Multiple(() =>
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resp.Headers.TryGetValues("X-Task-RowVersion", out var rvHeaders), Is.True);
            Assert.That(rvHeaders!.Single(), Is.EqualTo(latestRv));
            Assert.That(page!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page.Items, Has.Count.EqualTo(3));
            Assert.That(page.Items[0].RequestId, Is.EqualTo(idLatest));
            Assert.That(page.Items[0].Status, Is.EqualTo("Approved"));
            Assert.That(page.Items[0].SeatClass, Is.EqualTo("OwnerReserved"));
            Assert.That(page.Items[1].RequestId, Is.EqualTo(idLowTie));
            Assert.That(page.Items[2].RequestId, Is.EqualTo(idHighTie));
        });
    }

    [Test]
    public async Task IT_WPT_043_ConcurrentCrossTaskJoin_SameOrchardAndPhone_SerializesViaWorkerRegistryLockWithoutSqlViolation()
    {
        var (_, _, _, _, ownerId, ownerToken, orchardId, taskAId, rvA, taskBId, rvB) =
            await SeedTwoTasksInSameOrchardAsync();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invA = await CreateInvitationAsync(taskAId, rvA);
        var invB = await CreateInvitationAsync(taskBId, rvB);

        var bootA = await BootstrapAsync(ExtractRawToken(invA.InvitationUrl));
        var bootB = await BootstrapAsync(ExtractRawToken(invB.InvitationUrl));

        // Force both /join requests to overlap cleanly until both enter sp_getapplock acquisition
        var firstAcquiredRegistry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondAttemptedAcquire = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registryAcquireCount = 0;

        _harness.OnAfterAcquireAppLockAsync = async (resourceName, ct) =>
        {
            if (!MatchesLockResource(resourceName, "WorkerRegistry_", orchardId))
            {
                return;
            }

            if (Interlocked.Increment(ref registryAcquireCount) == 1)
            {
                firstAcquiredRegistry.TrySetResult();
                await secondAttemptedAcquire.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            }
        };

        _harness.OnBeforeAcquireAppLock = resourceName =>
        {
            if (MatchesLockResource(resourceName, "CareTask_Security_", taskBId) ||
                (registryAcquireCount >= 1 && MatchesLockResource(resourceName, "WorkerRegistry_", orchardId)))
            {
                secondAttemptedAcquire.TrySetResult();
            }
        };

        using var clientA = _factory.CreateClient();
        using var clientB = _factory.CreateClient();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootA.AccessToken);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootB.AccessToken);

        var taskCallA = clientA.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskAId}/join",
            new { name = "Concurrent Worker", phoneNumber = "0909888777" });

        await firstAcquiredRegistry.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var taskCallB = clientB.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskBId}/join",
            new { name = "Concurrent Worker B", phoneNumber = "0909888777" });

        var responses = await Task.WhenAll(taskCallA, taskCallB);
        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray();
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Accepted];

        Assert.That(statuses, Is.EquivalentTo(expectedStatuses),
            "Cross-task concurrent join with identical phone must serialize on WorkerRegistry_{orchardId} -> one 201 Created, one 202 Accepted.");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var workers = await db.Set<Worker>().AsNoTracking().Where(w => w.MemberOrchardId == orchardId).ToListAsync();
        Assert.That(workers, Has.Count.EqualTo(1));
        Assert.That(workers[0].PhoneNumber, Is.EqualTo("0909888777"));
    }

    [Test]
    public async Task IT_WPT_044_LifecycleInvalidation_Cancel_DetailsPersonal_AndRestoreEpoch_RejectAllTokensWithoutResurrection()
    {
        // Case A: Cancel CareTask
        var (_, _, _, _, _, owner1Token, _, cancelTaskId, cancelRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (cancelJoinJwt, cancelRecoveryJwt, cancelReqId, cancelTaskSid) =
            await SetupActiveSessionsAcrossAllThreeSchemesAsync(owner1Token, cancelTaskId, cancelRv, "0901000111");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner1Token);
        var latestCancelRv = await GetLatestTaskRowVersionAsync(cancelTaskId);
        var cancelResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{cancelTaskId}/cancel",
            new { cancellationReason = "Task cancelled", rowVersion = latestCancelRv });
        Assert.That(cancelResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await AssertAllTokensInvalidatedAsync(cancelTaskId, cancelJoinJwt, cancelRecoveryJwt, cancelReqId, cancelTaskSid);

        // Case B: UpdateCareTaskDetails switching Worker -> Personal
        var (_, _, _, _, _, owner2Token, _, detailsTaskId, detailsRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (detailsJoinJwt, detailsRecoveryJwt, detailsReqId, detailsTaskSid) =
            await SetupActiveSessionsAcrossAllThreeSchemesAsync(owner2Token, detailsTaskId, detailsRv, "0901000222");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner2Token);
        var latestDetailsRv = await GetLatestTaskRowVersionAsync(detailsTaskId);
        var switchResp = await _client.PutAsJsonAsync(
            $"/api/care-tasks/{detailsTaskId}/details",
            new
            {
                workInstructions = "Switched to personal execution",
                notes = (string?)null,
                executionMethod = "Personal",
                rowVersion = latestDetailsRv
            });
        Assert.That(switchResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await AssertAllTokensInvalidatedAsync(detailsTaskId, detailsJoinJwt, detailsRecoveryJwt, detailsReqId, detailsTaskSid);

        // Case C: RestoreEpoch fence rotation invalidates pre-restore tokens, redacts PII, preserves Worker master
        var (_, _, _, _, _, owner3Token, orchard3Id, restoreTaskId, restoreRv) =
            await SeedOwnerAndTaskAsync(CareTaskExecutionMethod.Worker);
        var (restoreJoinJwt, restoreRecoveryJwt, restoreReqId, restoreTaskSid) =
            await SetupActiveSessionsAcrossAllThreeSchemesAsync(owner3Token, restoreTaskId, restoreRv, "0901000333");

        using (var scope = _factory.Services.CreateScope())
        {
            var fenceCoordinator = scope.ServiceProvider.GetRequiredService<WorkerRestoreFenceCoordinator>();
            await fenceCoordinator.RotateRestoreEpochAndPurgeAsync($"epoch-{Guid.NewGuid():N}", CancellationToken.None);
        }

        await AssertAllTokensInvalidatedAsync(restoreTaskId, restoreJoinJwt, restoreRecoveryJwt, restoreReqId, restoreTaskSid);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var redactedReq = await verifyDb.Set<WorkerRejoinRequest>().AsNoTracking().SingleAsync(r => r.Id == restoreReqId);
            var preservedWorker = await verifyDb.Set<Worker>().AsNoTracking().SingleAsync(w => w.MemberOrchardId == orchard3Id);

            Assert.Multiple(() =>
            {
                Assert.That(redactedReq.State, Is.EqualTo(WorkerRejoinRequestState.Invalidated));
                Assert.That(redactedReq.RequestedName, Is.Null);
                Assert.That(redactedReq.RequestedPhone, Is.Null);
                Assert.That(preservedWorker.PhoneNumber, Is.EqualTo("0901000333"));
            });
        }
    }

    #endregion

    #region Private Helpers & Test Doubles

    private static (CustomWebApplicationFactory BaseFactory, WebApplicationFactoryWithOverrides ConfiguredFactory)
        CreateIsolatedFactory(
            FakeTimeProvider timeProvider,
            PortalTestCoordinationHarness harness,
            InMemoryPortalLoggerProvider logProvider)
    {
        var baseFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"wpt-it-{Guid.NewGuid():N}",
            permitLimit: 5000,
            timeProvider: timeProvider);

        var configured = new WebApplicationFactoryWithOverrides(baseFactory, harness, logProvider);
        return (baseFactory, configured);
    }

    private async Task<(
        string Username,
        string Email,
        string Password,
        string Role,
        Guid OwnerId,
        string OwnerToken,
        Guid OrchardId,
        Guid TaskId,
        string RowVersion)> SeedOwnerAndTaskAsync(CareTaskExecutionMethod executionMethod)
    {
        var (ownerToken, username, email, password, ownerId) =
            await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(scope.ServiceProvider, ownerId);
        var zone = await db.Set<Zone>().FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
        var today = _timeProvider.GetVietnamToday();

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        db.Set<VarietyLifecycle>().Add(lifecycle);
        await db.SaveChangesAsync();

        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
            $"S-{Guid.NewGuid():N}"[..16], today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
        var task = CareTask.CreateRoutine(
            seeded.OrchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            today.AddDays(1),
            executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone).Value;

        db.Set<CropSeason>().Add(season);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        var rowVersion = RowVersionHelper.ToBase64(task.RowVersion);
        return (username, email, password, Roles.OrchardOwner, ownerId, ownerToken, seeded.OrchardId, task.Id, rowVersion);
    }

    private async Task<(
        string Username,
        string Email,
        string Password,
        string Role,
        Guid OwnerId,
        string OwnerToken,
        Guid OrchardId,
        Guid TaskAId,
        string RowVersionA,
        Guid TaskBId,
        string RowVersionB)> SeedTwoTasksInSameOrchardAsync()
    {
        var (ownerToken, username, email, password, ownerId) =
            await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(scope.ServiceProvider, ownerId);
        var zone = await db.Set<Zone>().FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
        var today = _timeProvider.GetVietnamToday();

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        db.Set<VarietyLifecycle>().Add(lifecycle);
        await db.SaveChangesAsync();

        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
            $"S-{Guid.NewGuid():N}"[..16], today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;

        var taskA = CareTask.CreateRoutine(
            seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, today.AddDays(1),
            CareTaskExecutionMethod.Worker, cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;
        var taskB = CareTask.CreateRoutine(
            seeded.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, today.AddDays(2),
            CareTaskExecutionMethod.Worker, cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;

        db.Set<CropSeason>().Add(season);
        await db.CareTasks.AddRangeAsync(taskA, taskB);
        await db.SaveChangesAsync();

        return (username, email, password, Roles.OrchardOwner, ownerId, ownerToken, seeded.OrchardId,
            taskA.Id, RowVersionHelper.ToBase64(taskA.RowVersion),
            taskB.Id, RowVersionHelper.ToBase64(taskB.RowVersion));
    }

    private async Task<WorkerInvitationResponse> CreateInvitationAsync(Guid taskId, string rowVersion)
    {
        var resp = await _client.PostAsJsonAsync($"/api/care-tasks/{taskId}/worker-invitation", new { rowVersion });
        Assert.That(resp.StatusCode, Is.AnyOf(HttpStatusCode.Created, HttpStatusCode.OK));
        return (await resp.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive))!;
    }

    private async Task<WorkerBootstrapResponse> BootstrapAsync(string rawToken)
    {
        using var anonClient = _factory.CreateClient();
        var resp = await anonClient.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = rawToken });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await resp.Content.ReadFromJsonAsync<WorkerBootstrapResponse>(TestJsonOptions.CaseInsensitive))!;
    }

    private async Task<WorkerRecoveryReceiptResponse> SubmitRejoinAsync(
        string workerJoinToken,
        Guid taskId,
        string name,
        string phone)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerJoinToken);
        var resp = await client.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests",
            new { name, phoneNumber = phone });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        return (await resp.Content.ReadFromJsonAsync<WorkerRecoveryReceiptResponse>(TestJsonOptions.CaseInsensitive))!;
    }

    private async Task<HttpResponseMessage> PostBootstrapWithIpAsync(string rawToken, string forwardedIp)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/worker-portal/bootstrap")
        {
            Content = JsonContent.Create(new { invitationToken = rawToken })
        };
        req.Headers.Add("X-Forwarded-For", forwardedIp);
        return await _client.SendAsync(req);
    }

    private async Task<HttpResponseMessage> PostEmptyAsync(string requestUri)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, requestUri);
        return await _client.SendAsync(req);
    }

    private async Task<string> GetLatestTaskRowVersionAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        return RowVersionHelper.ToBase64(task.RowVersion);
    }

    private async Task<(string JoinJwt, string RecoveryJwt, Guid RejoinRequestId, Guid TaskSessionId)>
        SetupActiveSessionsAcrossAllThreeSchemesAsync(string ownerToken, Guid taskId, string rowVersion, string phone)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var invite = await CreateInvitationAsync(taskId, rowVersion);
        var rawToken = ExtractRawToken(invite.InvitationUrl);

        // 1) WorkerTask active session
        var bootTask = await BootstrapAsync(rawToken);
        using var taskClient = _factory.CreateClient();
        taskClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bootTask.AccessToken);
        var joinResp = await taskClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = "Lifecycle Worker", phoneNumber = phone });
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var sessionDto = (await joinResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive))!;
        var taskSid = Guid.Parse(new JwtSecurityTokenHandler { MapInboundClaims = false }
            .ReadJwtToken(sessionDto.AccessToken).Claims.First(c => c.Type == "sid").Value);

        // 2) Active WorkerJoin session (unconsumed)
        var bootJoin = await BootstrapAsync(rawToken);

        // 3) Active WorkerRecovery session + Approved request (not yet redeemed)
        var bootRec = await BootstrapAsync(rawToken);
        var receipt = await SubmitRejoinAsync(bootRec.AccessToken, taskId, "Lifecycle Worker", phone);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var worker = await db.Set<Worker>().AsNoTracking().SingleAsync(w => w.MemberOrchardId == owner.MemberOrchardId && w.PhoneNumber == phone);
        var reqEntity = await db.Set<WorkerRejoinRequest>().SingleAsync(r => r.Id == receipt.RequestId);
        var reqRv = RowVersionHelper.ToBase64(reqEntity.RowVersion);
        var latestTaskRv = RowVersionHelper.ToBase64(owner.RowVersion);

        var approveResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/worker-rejoin-requests/{receipt.RequestId}/approve",
            new { requestRowVersion = reqRv, taskRowVersion = latestTaskRv, selectedWorkerId = worker.Id });
        Assert.That(approveResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        return (bootJoin.AccessToken, receipt.AccessToken, receipt.RequestId, taskSid);
    }

    private async Task AssertAllTokensInvalidatedAsync(
        Guid taskId,
        string joinJwt,
        string recoveryJwt,
        Guid rejoinRequestId,
        Guid taskSessionId)
    {
        using var workerClient = _factory.CreateClient();

        workerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", joinJwt);
        var joinAfter = await workerClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests",
            new { name = "Retry", phoneNumber = "0900" });
        await AssertProblemErrorAsync(joinAfter, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        workerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recoveryJwt);
        var pollAfter = await workerClient.GetAsync($"/api/worker-portal/tasks/{taskId}/rejoin-requests/{rejoinRequestId}");
        var redeemAfter = await workerClient.PostAsync(
            $"/api/worker-portal/tasks/{taskId}/rejoin-requests/{rejoinRequestId}/redeem",
            content: null);

        await AssertProblemErrorAsync(pollAfter, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        await AssertProblemErrorAsync(redeemAfter, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var taskSession = await db.Set<WorkerPortalSession>().AsNoTracking().SingleAsync(s => s.Id == taskSessionId);
        var requestState = await db.Set<WorkerRejoinRequest>().AsNoTracking().SingleAsync(r => r.Id == rejoinRequestId);

        Assert.Multiple(() =>
        {
            Assert.That(taskSession.State, Is.AnyOf(WorkerSessionState.Revoked, WorkerSessionState.Invalidated));
            Assert.That(requestState.State, Is.EqualTo(WorkerRejoinRequestState.Invalidated));
        });
    }

    private static bool MatchesLockResource(string resourceName, string prefix, Guid id) =>
        resourceName.Contains(prefix, StringComparison.Ordinal) &&
        (resourceName.Contains(id.ToString("N"), StringComparison.OrdinalIgnoreCase) ||
         resourceName.Contains(id.ToString("D"), StringComparison.OrdinalIgnoreCase));

    private static string ExtractRawToken(string invitationUrl)
    {
        var parts = invitationUrl.Split("token=", 2, StringSplitOptions.None);
        Assert.That(parts, Has.Length.EqualTo(2), $"Unexpected invitationUrl format: {invitationUrl}");
        var raw = parts[1].Split('&', 2)[0];
        return Uri.UnescapeDataString(raw);
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True, "Response must include Cache-Control: no-store.");
            Assert.That(response.Headers.TryGetValues("X-Content-Type-Options", out var xcto), Is.True);
            Assert.That(xcto!.Single(), Is.EqualTo("nosniff"));
        });
    }

    private static async Task<string?> AssertProblemErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var errorCode = root.TryGetProperty("errorCode", out var codeEl) ? codeEl.GetString() : null;
        var traceId = root.TryGetProperty("traceId", out var traceEl) ? traceEl.GetString() : null;
        var detail = root.TryGetProperty("detail", out var detailEl) ? detailEl.GetString() : null;

        Assert.Multiple(() =>
        {
            Assert.That(errorCode, Is.EqualTo(expectedErrorCode), $"Body: {body}");
            Assert.That(traceId, Is.Not.Null.And.Not.Empty);
        });

        return detail;
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        string? secretNotToEcho = null)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain("traceId"));
            Assert.That(body, Does.Contain(expectedCode));
            if (secretNotToEcho is not null)
            {
                Assert.That(body, Does.Not.Contain(secretNotToEcho));
            }
        });
    }

    private static async Task AssertTooManyRequestsWithRetryAfterAsync(HttpResponseMessage response)
    {
        await AssertProblemErrorAsync(response, HttpStatusCode.TooManyRequests, "Common.TooManyRequests");
        AssertSecurityHeaders(response);
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.TryGetValues("Retry-After", out var values), Is.True);
            Assert.That(int.TryParse(values!.Single(), out var seconds), Is.True);
            Assert.That(seconds, Is.GreaterThanOrEqualTo(1));
        });
    }

    private sealed class WebApplicationFactoryWithOverrides(
        CustomWebApplicationFactory inner,
        PortalTestCoordinationHarness harness,
        InMemoryPortalLoggerProvider logProvider) : IAsyncDisposable, IDisposable
    {
        private readonly WebApplicationFactory<Program> _configured =
            inner.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ForwardedHeaders:KnownProxies:0", "127.0.0.1");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var keyBytes1 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerJoin-Test-Signing-Key-32B!"));
                    var keyBytes2 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerRecov-Test-SigningKey-32B!"));
                    var keyBytes3 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerTask-Test-Signing-Key-32B!"));

                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["WorkerJwt:Issuer"] = "HQSCare.WorkerPortal",
                        ["WorkerJwt:WorkerJoin:Audience"] = "HQSCare.WorkerJoin",
                        ["WorkerJwt:WorkerJoin:LifetimeMinutes"] = "5",
                        ["WorkerJwt:WorkerJoin:ActiveKid"] = "join-kid-it-1",
                        ["WorkerJwt:WorkerJoin:Keys:0:Kid"] = "join-kid-it-1",
                        ["WorkerJwt:WorkerJoin:Keys:0:Key"] = keyBytes1,
                        ["WorkerJwt:WorkerRecovery:Audience"] = "HQSCare.WorkerRecovery",
                        ["WorkerJwt:WorkerRecovery:LifetimeMinutes"] = "15",
                        ["WorkerJwt:WorkerRecovery:ActiveKid"] = "recovery-kid-it-1",
                        ["WorkerJwt:WorkerRecovery:Keys:0:Kid"] = "recovery-kid-it-1",
                        ["WorkerJwt:WorkerRecovery:Keys:0:Key"] = keyBytes2,
                        ["WorkerJwt:WorkerTask:Audience"] = "HQSCare.WorkerTask",
                        ["WorkerJwt:WorkerTask:LifetimeHours"] = "8",
                        ["WorkerJwt:WorkerTask:ActiveKid"] = "task-kid-it-1",
                        ["WorkerJwt:WorkerTask:Keys:0:Kid"] = "task-kid-it-1",
                        ["WorkerJwt:WorkerTask:Keys:0:Key"] = keyBytes3
                    });
                });

                builder.ConfigureLogging(logging => logging.AddProvider(logProvider));

                builder.ConfigureServices(services =>
                {
                    RequestFailureDiagnostics.Register(services, static context =>
                        HttpMethods.IsPost(context.Request.Method)
                        && ((context.Request.Path.StartsWithSegments("/api/care-tasks", out var remainder)
                                && remainder.Value?.EndsWith("/cancel", StringComparison.Ordinal) == true)
                            || (context.Request.Path.StartsWithSegments("/api/worker-portal/tasks", out var workerRemainder)
                                && workerRemainder.Value?.EndsWith("/join", StringComparison.Ordinal) == true)));
                    services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("127.0.0.1")));
                    services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                        .Configure<TimeProvider>((options, tp) =>
                        {
                            options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                                expires.HasValue
                                && tp.GetUtcNow().UtcDateTime is var now
                                && now < expires.Value
                                && (!notBefore.HasValue || notBefore.Value <= now);
                        });
                    DecorateService<IWorkerPortalTransactionFactory>(
                        services,
                        (innerFactory, _) => new SpyWorkerPortalTransactionFactory(innerFactory, harness));
                    DecorateService<IChangeHistoryRepository>(
                        services,
                        (innerRepo, _) => new FaultInjectingChangeHistoryRepository(innerRepo, harness));
                });
            });

        public IServiceProvider Services => _configured.Services;

        public HttpClient CreateClient() => _configured.CreateClient();

        public ValueTask DisposeAsync() => _configured.DisposeAsync();

        public void Dispose() => _configured.Dispose();

        private static void DecorateService<TService>(
            IServiceCollection services,
            Func<TService, IServiceProvider, TService> decorator)
            where TService : class
        {
            var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService));
            if (descriptor is null)
            {
                return;
            }

            services.Remove(descriptor);
            services.Add(new ServiceDescriptor(
                typeof(TService),
                sp =>
                {
                    var innerInstance = descriptor.ImplementationInstance as TService
                        ?? (descriptor.ImplementationFactory is not null
                            ? (TService)descriptor.ImplementationFactory(sp)
                            : (TService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!));
                    return decorator(innerInstance, sp);
                },
                descriptor.Lifetime));
        }
    }

    private sealed class PortalTestCoordinationHarness
    {
        private int _totalAcquireCalls;

        public ConcurrentQueue<int> NextAppLockReturnCodes { get; } = new();
        public List<string> AcquiredLockResources { get; } = [];
        public bool ThrowOnNextAuditAdd { get; set; }
        public bool ThrowOnNextCommit { get; set; }
        public int CommitCallCount { get; set; }
        public int TotalAppLockAcquireCalls => _totalAcquireCalls;
        public Func<CancellationToken, Task>? BeforeCommitAsyncHook { get; set; }
        public Action<string>? OnBeforeAcquireAppLock { get; set; }
        public Func<string, CancellationToken, Task>? OnAfterAcquireAppLockAsync { get; set; }

        public void RecordAcquireCall(string resourceName)
        {
            Interlocked.Increment(ref _totalAcquireCalls);
            lock (AcquiredLockResources)
            {
                AcquiredLockResources.Add(resourceName);
            }
        }

        public void ResetObservations()
        {
            Interlocked.Exchange(ref _totalAcquireCalls, 0);
            lock (AcquiredLockResources)
            {
                AcquiredLockResources.Clear();
            }

            while (NextAppLockReturnCodes.TryDequeue(out _))
            {
            }

            ThrowOnNextAuditAdd = false;
            ThrowOnNextCommit = false;
            CommitCallCount = 0;
            BeforeCommitAsyncHook = null;
            OnBeforeAcquireAppLock = null;
            OnAfterAcquireAppLockAsync = null;
        }
    }

    private sealed class SpyWorkerPortalTransactionFactory(
        IWorkerPortalTransactionFactory inner,
        PortalTestCoordinationHarness harness) : IWorkerPortalTransactionFactory
    {
        public async Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default)
        {
            var innerSession = await inner.BeginTransactionAsync(ct);
            return new SpyWorkerPortalTransactionSession(innerSession, harness);
        }
    }

    private sealed class SpyWorkerPortalTransactionSession(
        IWorkerPortalTransactionSession inner,
        PortalTestCoordinationHarness harness) : IWorkerPortalTransactionSession
    {
        public bool IsTransportConnected => inner.IsTransportConnected;

        public async Task<int> AcquireAppLockAsync(string resourceName, int timeoutMilliseconds, CancellationToken ct = default)
        {
            harness.OnBeforeAcquireAppLock?.Invoke(resourceName);
            harness.RecordAcquireCall(resourceName);

            if (harness.NextAppLockReturnCodes.TryDequeue(out var injectedCode))
            {
                return injectedCode;
            }

            var code = await inner.AcquireAppLockAsync(resourceName, timeoutMilliseconds, ct);
            if (harness.OnAfterAcquireAppLockAsync is not null)
            {
                await harness.OnAfterAcquireAppLockAsync(resourceName, ct);
            }

            return code;
        }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            harness.CommitCallCount++;
            if (harness.BeforeCommitAsyncHook is not null)
            {
                await harness.BeforeCommitAsyncHook(ct);
            }

            if (harness.ThrowOnNextCommit)
            {
                harness.ThrowOnNextCommit = false;
                throw new IOException("Simulated commit transport drop.");
            }

            await inner.CommitAsync(ct);
        }

        public Task RollbackAsync(CancellationToken ct = default) => inner.RollbackAsync(ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class FaultInjectingChangeHistoryRepository(
        IChangeHistoryRepository inner,
        PortalTestCoordinationHarness harness) : IChangeHistoryRepository
    {
        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            if (harness.ThrowOnNextAuditAdd)
            {
                harness.ThrowOnNextAuditAdd = false;
                throw new InvalidOperationException("Simulated downstream ChangeHistory persistence failure.");
            }

            return inner.AddAsync(history, ct);
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            if (harness.ThrowOnNextAuditAdd)
            {
                harness.ThrowOnNextAuditAdd = false;
                throw new InvalidOperationException("Simulated downstream ChangeHistory batch persistence failure.");
            }

            return inner.AddRangeAsync(histories, ct);
        }
    }

    private sealed class InMemoryPortalLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new SinkLogger(Messages);

        public void Dispose() { }

        private sealed class SinkLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                messages.Enqueue(formatter(state, exception));
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    #endregion
}
