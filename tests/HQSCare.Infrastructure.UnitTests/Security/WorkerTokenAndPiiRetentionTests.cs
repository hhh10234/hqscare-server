using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Authentication;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Security;

/// <summary>
/// Unit tests for Worker Portal JWT schemes (5m/15m/8h), retiring kids and emergency revocation (SEC-WP-01/02/09),
/// 5m/7d PII retention and RestoreEpoch fencing (PII-CLEANUP-01, AC-WP-09),
/// and <see cref="ICurrentUser"/> segregation across User and Worker principals (R2, SEC-WP-07).
/// </summary>
[TestFixture]
public sealed class WorkerTokenAndPiiRetentionTests
{
    private static readonly DateTimeOffset _baseUtc = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private FakeTimeProvider _timeProvider = null!;
    private WorkerJwtOptions _workerJwtOptions = null!;
    private JwtOptions _ownerJwtOptions = null!;
    private WorkerTokenService _tokenService = null!;

    private static string NewBase64Key() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(_baseUtc);
        _ownerJwtOptions = new JwtOptions
        {
            Key = NewBase64Key(),
            Issuer = "HQSCare",
            Audience = "HQSCareClient"
        };

        _workerJwtOptions = new WorkerJwtOptions
        {
            Issuer = "HQSCare.WorkerPortal",
            WorkerJoin = new WorkerJwtSchemeOptions
            {
                Audience = "HQSCare.WorkerJoin",
                LifetimeMinutes = 5,
                ActiveKid = "join-kid-v2",
                Keys =
                [
                    new WorkerSigningKeyOptions { Kid = "join-kid-v2", Key = NewBase64Key() },
                    new WorkerSigningKeyOptions { Kid = "join-kid-v1", Key = NewBase64Key(), RetireAtUtc = _baseUtc.AddMinutes(30) }
                ]
            },
            WorkerRecovery = new WorkerJwtSchemeOptions
            {
                Audience = "HQSCare.WorkerRecovery",
                LifetimeMinutes = 15,
                ActiveKid = "recovery-kid-v2",
                Keys =
                [
                    new WorkerSigningKeyOptions { Kid = "recovery-kid-v2", Key = NewBase64Key() },
                    new WorkerSigningKeyOptions { Kid = "recovery-kid-v1", Key = NewBase64Key(), RetireAtUtc = _baseUtc.AddMinutes(30) }
                ]
            },
            WorkerTask = new WorkerJwtSchemeOptions
            {
                Audience = "HQSCare.WorkerTask",
                LifetimeHours = 8,
                ActiveKid = "task-kid-v2",
                Keys =
                [
                    new WorkerSigningKeyOptions { Kid = "task-kid-v2", Key = NewBase64Key() },
                    new WorkerSigningKeyOptions { Kid = "task-kid-v1", Key = NewBase64Key(), RetireAtUtc = _baseUtc.AddHours(10) }
                ]
            },
            EmergencyRejectedKids = []
        };

        _tokenService = new WorkerTokenService(
            Microsoft.Extensions.Options.Options.Create(_workerJwtOptions),
            _timeProvider);
    }

    [Test]
    public void WorkerJwtOptionsValidator_WhenKeyIsTooShortOrIssuerMatchesOwner_FailsValidation()
    {
        var validator = new WorkerJwtOptionsValidator(Microsoft.Extensions.Options.Options.Create(_ownerJwtOptions));

        var weakOptions = new WorkerJwtOptions
        {
            Issuer = "HQSCare",
            WorkerJoin = new WorkerJwtSchemeOptions
            {
                Audience = "HQSCare.WorkerJoin",
                LifetimeMinutes = 5,
                ActiveKid = "k1",
                Keys = [new WorkerSigningKeyOptions { Kid = "k1", Key = Convert.ToBase64String(new byte[16]) }]
            },
            WorkerRecovery = _workerJwtOptions.WorkerRecovery,
            WorkerTask = _workerJwtOptions.WorkerTask
        };

        var result = validator.Validate(null, weakOptions);

        Assert.That(result.Failed, Is.True);
        Assert.That(result.Failures, Has.Some.Matches<string>(f =>
            f.Contains("Issuer", StringComparison.Ordinal) || f.Contains("256", StringComparison.Ordinal)));
    }

    [Test]
    public void IssueAndValidate_ThreeSchemes_EnforceExactLifetimesClaimsAndCrossSchemeIsolation()
    {
        var taskId = Guid.NewGuid();
        var joinSid = Guid.NewGuid();
        var recoverySid = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var taskSid = Guid.NewGuid();
        var workerId = Guid.NewGuid();
        const int generation = 3;
        const string restoreEpoch = "epoch-1";

        var joinToken = _tokenService.IssueWorkerJoinToken(joinSid, taskId, generation, restoreEpoch);
        var recoveryToken = _tokenService.IssueWorkerRecoveryToken(recoverySid, requestId, taskId, generation, restoreEpoch);
        var taskToken = _tokenService.IssueWorkerTaskToken(workerId, taskSid, taskId, generation, restoreEpoch);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var joinJwt = handler.ReadJwtToken(joinToken.AccessToken);
        var recoveryJwt = handler.ReadJwtToken(recoveryToken.AccessToken);
        var taskJwt = handler.ReadJwtToken(taskToken.AccessToken);

        Assert.Multiple(() =>
        {
            Assert.That(joinToken.ExpiresAt, Is.EqualTo(_baseUtc.AddMinutes(5)));
            Assert.That(recoveryToken.ExpiresAt, Is.EqualTo(_baseUtc.AddMinutes(15)));
            Assert.That(taskToken.ExpiresAt, Is.EqualTo(_baseUtc.AddHours(8)));

            Assert.That(joinJwt.Header.Alg, Is.EqualTo(SecurityAlgorithms.HmacSha256));
            Assert.That(joinJwt.Header.Kid, Is.EqualTo("join-kid-v2"));
            Assert.That(joinJwt.Claims.First(c => c.Type == "purpose").Value, Is.EqualTo("WorkerJoin"));
            Assert.That(joinJwt.Claims.First(c => c.Type == "sid").Value, Is.EqualTo(joinSid.ToString()));
            Assert.That(joinJwt.Claims.First(c => c.Type == "taskId").Value, Is.EqualTo(taskId.ToString()));
            Assert.That(joinJwt.Claims.First(c => c.Type == "generation").Value, Is.EqualTo("3"));
            Assert.That(joinJwt.Claims.First(c => c.Type == "restoreEpoch").Value, Is.EqualTo(restoreEpoch));
            Assert.That(joinJwt.Claims.Any(c => c.Type is "phoneNumber" or "name" or "email"), Is.False);

            Assert.That(recoveryJwt.Claims.First(c => c.Type == "purpose").Value, Is.EqualTo("WorkerRecovery"));
            Assert.That(recoveryJwt.Claims.First(c => c.Type == "requestId").Value, Is.EqualTo(requestId.ToString()));

            Assert.That(taskJwt.Claims.First(c => c.Type == "purpose").Value, Is.EqualTo("WorkerTask"));
            Assert.That(taskJwt.Claims.First(c => c.Type == "workerId").Value, Is.EqualTo(workerId.ToString()));
        });

        // Valid under own scheme; rejected under other schemes or Owner scheme
        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(joinToken.AccessToken, WorkerPortalSchemes.WorkerJoin).IsValid, Is.True);
            Assert.That(_tokenService.ValidateToken(joinToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.False);
            Assert.That(_tokenService.ValidateToken(joinToken.AccessToken, WorkerPortalSchemes.WorkerRecovery).IsValid, Is.False);

            Assert.That(_tokenService.ValidateToken(recoveryToken.AccessToken, WorkerPortalSchemes.WorkerRecovery).IsValid, Is.True);
            Assert.That(_tokenService.ValidateToken(recoveryToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.False);

            Assert.That(_tokenService.ValidateToken(taskToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.True);
            Assert.That(_tokenService.ValidateToken(taskToken.AccessToken, WorkerPortalSchemes.WorkerJoin).IsValid, Is.False);
        });

        // Reject alg=none unsigned JWT
        var unsignedJwt = new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(
                issuer: _workerJwtOptions.Issuer,
                audience: _workerJwtOptions.WorkerTask.Audience,
                claims: [new Claim("sub", taskSid.ToString()), new Claim("purpose", "WorkerTask")]));
        Assert.That(_tokenService.ValidateToken(unsignedJwt, WorkerPortalSchemes.WorkerTask).IsValid, Is.False);

        // ClockSkew = TimeSpan.Zero enforcement via FakeTimeProvider
        _timeProvider.Advance(TimeSpan.FromMinutes(5));
        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(joinToken.AccessToken, WorkerPortalSchemes.WorkerJoin).IsValid, Is.False,
                "WorkerJoin 5m JWT must expire immediately at exp with ClockSkew = TimeSpan.Zero.");
            Assert.That(_tokenService.ValidateToken(recoveryToken.AccessToken, WorkerPortalSchemes.WorkerRecovery).IsValid, Is.True);
            Assert.That(_tokenService.ValidateToken(taskToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.True);
        });

        _timeProvider.Advance(TimeSpan.FromMinutes(10));
        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(recoveryToken.AccessToken, WorkerPortalSchemes.WorkerRecovery).IsValid, Is.False,
                "WorkerRecovery 15m JWT must expire at 15m.");
            Assert.That(_tokenService.ValidateToken(taskToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.True);
        });

        _timeProvider.Advance(TimeSpan.FromHours(7).Add(TimeSpan.FromMinutes(45)));
        Assert.That(_tokenService.ValidateToken(taskToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.False,
            "WorkerTask 8h absolute JWT must expire at 8h.");
    }

    [Test]
    public void RetiringKidAndEmergencyRevocation_ValidatesUntilRetireWindow_AndRejectsEmergencyRevokedKidImmediately()
    {
        var taskId = Guid.NewGuid();
        var sid = Guid.NewGuid();
        var workerId = Guid.NewGuid();

        // Issue a token signed specifically with retiring key task-kid-v1
        var retiringToken = _tokenService.IssueWorkerTaskTokenWithKid(
            workerId, sid, taskId, generation: 1, restoreEpoch: "epoch-1", kid: "task-kid-v1");

        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(retiringToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.True,
                "Retiring kid must remain accepted before RetireAtUtc.");
            Assert.That(_tokenService.CanReplayKid(WorkerPortalSchemes.WorkerTask, "task-kid-v1"), Is.True,
                "Retiring kid must remain replay-eligible inside retiring window.");
        });

        // Emergency revocation immediately rejects both validation and replay without waiting for TTL
        _workerJwtOptions.EmergencyRejectedKids.Add("task-kid-v1");

        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(retiringToken.AccessToken, WorkerPortalSchemes.WorkerTask).IsValid, Is.False,
                "Emergency-revoked kid must be rejected immediately for validation.");
            Assert.That(_tokenService.CanReplayKid(WorkerPortalSchemes.WorkerTask, "task-kid-v1"), Is.False,
                "Emergency-revoked kid must be rejected immediately for replay/materialization.");
        });
    }

    [Test]
    public void RetiringKid_AfterRetireAtUtc_IsRejectedForValidationAndReplay()
    {
        var retiringToken = _tokenService.IssueWorkerJoinTokenWithKid(
            Guid.NewGuid(), Guid.NewGuid(), generation: 1, restoreEpoch: "epoch-1", kid: "join-kid-v1");

        Assert.That(_tokenService.ValidateToken(retiringToken.AccessToken, WorkerPortalSchemes.WorkerJoin).IsValid, Is.True);

        // Advance beyond RetireAtUtc (30m) while checking retiring key expiry
        _timeProvider.Advance(TimeSpan.FromMinutes(31));

        Assert.Multiple(() =>
        {
            Assert.That(_tokenService.ValidateToken(retiringToken.AccessToken, WorkerPortalSchemes.WorkerJoin).IsValid, Is.False);
            Assert.That(_tokenService.CanReplayKid(WorkerPortalSchemes.WorkerJoin, "join-kid-v1"), Is.False);
        });
    }

    [Test]
    public async Task PiiRetentionCoordinator_RedactsJoinIntentAfter5MinutesAndRecoveryCopyAfter7DaysWithoutLoggingPii()
    {
        var store = new FakeWorkerPiiRetentionStore();
        var logger = new FakeLogger<WorkerPiiRetentionCoordinator>();
        var coordinator = new WorkerPiiRetentionCoordinator(store, _timeProvider, logger);

        var taskId = Guid.NewGuid();
        var worker = Worker.Create(Guid.NewGuid(), "Nguyen Van Master", "0909111222", _baseUtc).Value;

        var joinSession = WorkerPortalSession.CreateWorkerJoin(
            id: Guid.NewGuid(),
            careTaskId: taskId,
            invitationGeneration: 1,
            restoreEpoch: "epoch-1",
            admissionReceiptId: "rcpt-1",
            issuedKid: "join-kid-v2",
            jti: Guid.NewGuid(),
            issuedAt: _baseUtc,
            expiresAt: _baseUtc.AddMinutes(5));
        joinSession.RecordAttemptIntent(WorkerAttemptMode.Join, "Nguyen Join PII", "0911222333");

        var rejoinRequest = WorkerRejoinRequest.Create(
            id: Guid.NewGuid(),
            careTaskId: taskId,
            invitationGeneration: 1,
            restoreEpoch: "epoch-1",
            requesterBootstrapSid: joinSession.Id,
            seatClass: WorkerSeatClass.Public,
            reservationId: null,
            requestedName: "Tran Recovery PII",
            requestedPhone: "0988777666",
            issuedRecoveryKid: "recovery-kid-v2",
            recoveryJti: Guid.NewGuid(),
            createdAt: _baseUtc,
            expiresAt: _baseUtc.AddMinutes(15));
        rejoinRequest.Deny(Guid.NewGuid(), _baseUtc.AddMinutes(2));

        store.Sessions.Add(joinSession);
        store.RejoinRequests.Add(rejoinRequest);
        store.Workers.Add(worker);

        // Before 5m: neither Join intent nor 7d recovery PII is redacted
        _timeProvider.Advance(TimeSpan.FromMinutes(4));
        await coordinator.RunPeriodicAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(joinSession.CanonicalName, Is.EqualTo("Nguyen Join PII"));
            Assert.That(joinSession.IntentRedactedAt, Is.Null);
            Assert.That(rejoinRequest.RequestedName, Is.EqualTo("Tran Recovery PII"));
            Assert.That(rejoinRequest.PiiRedactedAt, Is.Null);
        });

        // At 5m: Join intent PII is redacted immediately; 7d recovery copy still retained until day 7
        _timeProvider.Advance(TimeSpan.FromMinutes(1));
        await coordinator.RunPeriodicAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(joinSession.CanonicalName, Is.Null);
            Assert.That(joinSession.CanonicalPhoneNumber, Is.Null);
            Assert.That(joinSession.IntentRedactedAt, Is.EqualTo(_baseUtc.AddMinutes(5)));
            Assert.That(rejoinRequest.RequestedName, Is.EqualTo("Tran Recovery PII"));
            Assert.That(rejoinRequest.PiiRedactedAt, Is.Null);
        });

        // Just before 7d from EffectiveTerminalAt: recovery copy still retained; at 7d: redacted
        _timeProvider.SetUtcNow(rejoinRequest.EffectiveTerminalAt!.Value.AddDays(7).AddSeconds(-1));
        await coordinator.RunPeriodicAsync(CancellationToken.None);
        Assert.That(rejoinRequest.RequestedName, Is.EqualTo("Tran Recovery PII"));

        _timeProvider.SetUtcNow(rejoinRequest.EffectiveTerminalAt!.Value.AddDays(7));
        await coordinator.RunPeriodicAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rejoinRequest.RequestedName, Is.Null);
            Assert.That(rejoinRequest.RequestedPhone, Is.Null);
            Assert.That(rejoinRequest.PiiRedactedAt, Is.Not.Null);
            Assert.That(worker.Name, Is.EqualTo("Nguyen Van Master"), "Worker master record must never be redacted or deleted.");
            Assert.That(worker.PhoneNumber, Is.EqualTo("0909111222"));
            Assert.That(store.ChangeHistoryCount, Is.EqualTo(0), "PII cleanup must not write PII copies into ChangeHistory.");
            Assert.That(logger.Messages.All(m =>
                !m.Contains("Nguyen Join PII", StringComparison.Ordinal) &&
                !m.Contains("0911222333", StringComparison.Ordinal) &&
                !m.Contains("Tran Recovery PII", StringComparison.Ordinal) &&
                !m.Contains("0988777666", StringComparison.Ordinal)),
                Is.True,
                "Retention logs must never emit raw PII.");
        });
    }

    [Test]
    public async Task RestoreEpochFence_InvalidatesPreRestoreTokensInvitationsAndRedactsAllPreRestorePii()
    {
        var store = new FakeWorkerPiiRetentionStore();
        var taskId = Guid.NewGuid();
        var worker = Worker.Create(Guid.NewGuid(), "Le Master", "0903334444", _baseUtc).Value;
        var root = WorkerSecurityRoot.Create("dep-1", "epoch-1", _baseUtc);
        var taskState = WorkerTaskSecurityState.Create(taskId, generation: 1, restoreEpoch: "epoch-1", _baseUtc);
        var activeJoin = WorkerPortalSession.CreateWorkerJoin(
            Guid.NewGuid(), taskId, 1, "epoch-1", "rcpt-restore", "join-kid-v2", Guid.NewGuid(), _baseUtc, _baseUtc.AddMinutes(5));
        activeJoin.RecordAttemptIntent(WorkerAttemptMode.Join, "Pending Join PII", "0905556666");
        var pendingRejoin = WorkerRejoinRequest.Create(
            Guid.NewGuid(), taskId, 1, "epoch-1", activeJoin.Id, WorkerSeatClass.Public, null,
            "Pending Rejoin PII", "0907778888", "recovery-kid-v2", Guid.NewGuid(), _baseUtc, _baseUtc.AddMinutes(15));

        store.SecurityRoot = root;
        store.TaskStates.Add(taskState);
        store.Sessions.Add(activeJoin);
        store.RejoinRequests.Add(pendingRejoin);
        store.Workers.Add(worker);

        var fenceCoordinator = new WorkerRestoreFenceCoordinator(store, _timeProvider);
        _timeProvider.Advance(TimeSpan.FromMinutes(1));
        var newEpoch = await fenceCoordinator.RotateRestoreEpochAndPurgeAsync("epoch-2", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(newEpoch, Is.EqualTo("epoch-2"));
            Assert.That(root.RestoreEpoch, Is.EqualTo("epoch-2"));
            Assert.That(taskState.RestoreEpoch, Is.EqualTo("epoch-2"));
            Assert.That(taskState.IsClosed, Is.True);
            Assert.That(activeJoin.State, Is.EqualTo(WorkerSessionState.Invalidated));
            Assert.That(activeJoin.CanonicalName, Is.Null);
            Assert.That(activeJoin.CanonicalPhoneNumber, Is.Null);
            Assert.That(pendingRejoin.State, Is.EqualTo(WorkerRejoinRequestState.Invalidated));
            Assert.That(pendingRejoin.RequestedName, Is.Null);
            Assert.That(pendingRejoin.RequestedPhone, Is.Null);
            Assert.That(worker.Name, Is.EqualTo("Le Master"));
            Assert.That(worker.PhoneNumber, Is.EqualTo("0903334444"));
        });
    }

    [Test]
    public void CurrentUser_SegregatesUserVsWorkerPrincipals_EnforcingIdThrowsAndIdOrNullIsNull()
    {
        var userId = Guid.NewGuid();
        var userSid = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var workerId = Guid.NewGuid();
        var workerSid = Guid.NewGuid();
        var requestId = Guid.NewGuid();

        var accessor = new HttpContextAccessor();
        var currentUser = new CurrentUser(accessor);

        // 1. OrchardOwner User principal
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim("sid", userSid.ToString()),
                new Claim(ClaimTypes.Role, Roles.OrchardOwner)
            ], "Bearer"))
        };

        Assert.Multiple(() =>
        {
            Assert.That(currentUser.Id, Is.EqualTo(userId));
            Assert.That(currentUser.IdOrNull, Is.EqualTo(userId));
            Assert.That(currentUser.SessionId, Is.EqualTo(userSid));
            Assert.That(currentUser.IsInRole(Roles.OrchardOwner), Is.True);
            Assert.That(currentUser.ActorContext, Is.EqualTo(ActorContext.User(userId, userSid)));
        });

        // 2. WorkerJoin principal (has sub = workerSid GUID, but purpose = WorkerJoin -> IdOrNull MUST be null, Id MUST throw!)
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", workerSid.ToString()),
                new Claim("sid", workerSid.ToString()),
                new Claim("taskId", taskId.ToString()),
                new Claim("generation", "2"),
                new Claim("purpose", "WorkerJoin")
            ], WorkerPortalSchemes.WorkerJoin))
        };

        Assert.Multiple(() =>
        {
            Assert.That(currentUser.IdOrNull, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = currentUser.Id);
            Assert.That(currentUser.ActorContext, Is.EqualTo(ActorContext.WorkerJoin(workerSid, taskId, 2)));
        });

        // 3. WorkerRecovery principal
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", workerSid.ToString()),
                new Claim("sid", workerSid.ToString()),
                new Claim("requestId", requestId.ToString()),
                new Claim("taskId", taskId.ToString()),
                new Claim("generation", "2"),
                new Claim("purpose", "WorkerRecovery")
            ], WorkerPortalSchemes.WorkerRecovery))
        };

        Assert.Multiple(() =>
        {
            Assert.That(currentUser.IdOrNull, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = currentUser.Id);
            Assert.That(currentUser.ActorContext, Is.EqualTo(ActorContext.WorkerRecovery(workerSid, requestId, taskId, 2)));
        });

        // 4. WorkerTask principal
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", workerSid.ToString()),
                new Claim("sid", workerSid.ToString()),
                new Claim("workerId", workerId.ToString()),
                new Claim("taskId", taskId.ToString()),
                new Claim("generation", "2"),
                new Claim("purpose", "WorkerTask")
            ], WorkerPortalSchemes.WorkerTask))
        };

        Assert.Multiple(() =>
        {
            Assert.That(currentUser.IdOrNull, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = currentUser.Id);
            Assert.That(currentUser.ActorContext, Is.EqualTo(ActorContext.WorkerTask(workerId, workerSid, taskId, 2)));
        });

        // 5. Unauthenticated
        accessor.HttpContext = new DefaultHttpContext();
        Assert.Multiple(() =>
        {
            Assert.That(currentUser.IdOrNull, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _ = currentUser.Id);
            Assert.That(currentUser.ActorContext, Is.EqualTo(ActorContext.Anonymous));
        });
    }

    private sealed class FakeWorkerPiiRetentionStore : IWorkerPiiRetentionStore
    {
        public WorkerSecurityRoot? SecurityRoot { get; set; }
        public List<WorkerTaskSecurityState> TaskStates { get; } = [];
        public List<WorkerPortalSession> Sessions { get; } = [];
        public List<WorkerRejoinRequest> RejoinRequests { get; } = [];
        public List<WorkerRejoinAdmissionReservation> Reservations { get; } = [];
        public List<Worker> Workers { get; } = [];
        public int ChangeHistoryCount { get; set; }

        public Task<int> RedactExpiredJoinIntentsBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default)
        {
            var expired = Sessions
                .Where(s => s.Purpose == WorkerPortalPurpose.WorkerJoin && s.ExpiresAt <= utcNow && s.IntentRedactedAt is null)
                .ToList();
            foreach (var session in expired)
            {
                session.RedactAttemptIntent(utcNow);
            }

            return Task.FromResult(expired.Count);
        }

        public Task<int> RedactExpiredRecoveryCopiesBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default)
        {
            var due = RejoinRequests
                .Where(r => r.PiiDeleteDueAt is not null && r.PiiDeleteDueAt <= utcNow && r.PiiRedactedAt is null)
                .ToList();
            foreach (var request in due)
            {
                request.RedactPii(utcNow);
            }

            return Task.FromResult(due.Count);
        }

        public Task<bool> HasPendingRedactionsAsync(DateTimeOffset utcNow, CancellationToken ct = default)
        {
            var pending = Sessions.Any(s => s.Purpose == WorkerPortalPurpose.WorkerJoin && s.ExpiresAt <= utcNow && s.IntentRedactedAt is null)
                || RejoinRequests.Any(r => r.PiiDeleteDueAt is not null && r.PiiDeleteDueAt <= utcNow && r.PiiRedactedAt is null);
            return Task.FromResult(pending);
        }

        public Task<string> RotateRestoreEpochAndPurgePreRestoreAsync(string newRestoreEpoch, DateTimeOffset utcNow, CancellationToken ct = default)
        {
            SecurityRoot?.RotateEpoch(newRestoreEpoch, utcNow);
            foreach (var state in TaskStates.Where(s => !string.Equals(s.RestoreEpoch, newRestoreEpoch, StringComparison.Ordinal)))
            {
                state.CloseForRestore(newRestoreEpoch, utcNow);
            }

            foreach (var session in Sessions.Where(s => !string.Equals(s.RestoreEpoch, newRestoreEpoch, StringComparison.Ordinal)))
            {
                session.InvalidateForRestore(utcNow);
            }

            foreach (var request in RejoinRequests.Where(r => !string.Equals(r.RestoreEpoch, newRestoreEpoch, StringComparison.Ordinal)))
            {
                request.InvalidateAndRedactForRestore(utcNow);
            }

            foreach (var reservation in Reservations.Where(r => !string.Equals(r.RestoreEpoch, newRestoreEpoch, StringComparison.Ordinal)))
            {
                reservation.InvalidateForRestore();
            }

            return Task.FromResult(newRestoreEpoch);
        }
    }

    private sealed class FakeLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Enqueue(formatter(state, exception));
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
