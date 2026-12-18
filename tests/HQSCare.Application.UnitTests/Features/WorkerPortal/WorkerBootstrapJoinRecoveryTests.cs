using System.Security.Cryptography;
using System.Text;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Commands.BootstrapWorker;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.JoinWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.PollWorkerRecovery;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.UnitTests.Features.WorkerPortal;

/// <summary>
/// Unit tests for Worker Portal bootstrap, join, explicit rejoin, recovery polling, and recovery redemption (W1-W5).
/// Covers UT-WPT-006..015 per SPEC §1.2, §2, §3, §6.
/// </summary>
[TestFixture]
public sealed class WorkerBootstrapJoinRecoveryTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 11, 0, 0, TimeSpan.Zero);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeWorkerRepository _workerRepo = null!;
    private FakeWorkerSecurityRepository _securityRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeWorkerInvitationProtector _protector = null!;
    private FakeWorkerTokenIssuer _tokenIssuer = null!;
    private FakeWorkerPortalCoordinator _coordinator = null!;
    private FakeWorkerCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    private Guid _orchardId;
    private CareTask _taskA = null!;
    private string _rawInvitationToken = null!;

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    [SetUp]
    public void SetUp()
    {
        _orchardId = Guid.NewGuid();
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("203.0.113.5");
        _careTaskRepo = new FakeCareTaskRepository();
        _workerRepo = new FakeWorkerRepository();
        _securityRepo = new FakeWorkerSecurityRepository(_now);
        _historyRepo = new FakeChangeHistoryRepository();
        _protector = new FakeWorkerInvitationProtector();
        _tokenIssuer = new FakeWorkerTokenIssuer(_timeProvider);
        _coordinator = new FakeWorkerPortalCoordinator();
        _currentUser = new FakeWorkerCurrentUser(ActorContext.Anonymous);

        var zone = Zone.Create(_orchardId, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(_orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, lifecycle.Id, sStage.Id,
            "Season 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", _today.AddDays(30)).Value;

        _taskA = CareTask.CreateRoutine(
            _orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            CareTaskExecutionMethod.Worker,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone).Value;

        _rawInvitationToken = _protector.GenerateRawToken();
        var hash = _protector.HashToken(_rawInvitationToken);
        var protectedToken = _protector.ProtectToken(_taskA.Id, 1, _rawInvitationToken);
        _taskA.ActivateInvitation(hash, protectedToken);
        FakeCareTaskRepository.SetRowVersion(_taskA, [1, 2, 3, 4, 5, 6, 7, 8]);
        _careTaskRepo.Tasks.Add(_taskA);
        _securityRepo.Tasks.Add(_taskA);
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_taskA.Id, 1, "epoch-1", _now));
    }

    #region UT-WPT-006: Capability-Shape Decision Seam

    [Test]
    public void UT_WPT_006_CapabilityShapeEvaluator_Validates43CharCanonicalBase64UrlWithoutValidationFailed()
    {
        var valid43 = _protector.GenerateRawToken();
        var short42 = valid43[..42];
        var padded44 = valid43 + "=";
        var withPlus = "+" + valid43[1..];
        var withSlash = "/" + valid43[1..];

        var validRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(valid43);
        var shortRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(short42);
        var paddedRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(padded44);
        var nullRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(null);
        var emptyRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(string.Empty);
        var whitespaceRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape("   ");
        var plusRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(withPlus);
        var slashRes = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(withSlash);

        Result<byte[]>[] failedResults = [shortRes, paddedRes, nullRes, emptyRes, whitespaceRes, plusRes, slashRes];

        Assert.Multiple(() =>
        {
            Assert.That(validRes.IsSuccess, Is.True);
            Assert.That(validRes.Value, Has.Length.EqualTo(32));

            foreach (var failed in failedResults)
            {
                Assert.That(failed.IsFailure, Is.True);
                Assert.That(failed.Error.Type, Is.EqualTo(ErrorType.Unauthorized));
                Assert.That(failed.Error.Code, Is.EqualTo(WorkerPortalErrors.InvitationRejected.Code));
            }
        });
    }

    #endregion

    #region UT-WPT-007: Public Bootstrap Auth Exchange (W1)

    [Test]
    public async Task UT_WPT_007_BootstrapWorker_WithValidToken_Issues5MinWorkerJoinJwtWithoutCreatingWorkerOrMutatingTask()
    {
        var handler = new BootstrapWorkerCommandHandler(
            _securityRepo, _protector, _tokenIssuer, _coordinator, _timeProvider, _clientIpProvider);

        var result = await handler.Handle(new BootstrapWorkerCommand(_rawInvitationToken), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        WorkerBootstrapResponse dto = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(dto.TokenType, Is.EqualTo("Bearer"));
            Assert.That(dto.ExpiresAt, Is.EqualTo(_now.AddMinutes(5)));
            Assert.That(dto.AdmissionReceiptId, Is.Not.Null.And.Not.Empty);
            Assert.That(dto.AccessToken, Does.Contain("WorkerJoin"));
            Assert.That(_workerRepo.Workers, Is.Empty, "Bootstrap must not create Worker records.");
            Assert.That(_taskA.AssignedWorkers, Is.Empty, "Bootstrap must not attach CareTaskWorker.");
            Assert.That(_taskA.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(_securityRepo.Sessions, Has.Count.EqualTo(1));
            Assert.That(_securityRepo.Sessions[0].Purpose, Is.EqualTo(WorkerPortalPurpose.WorkerJoin));
            Assert.That(_securityRepo.Sessions[0].State, Is.EqualTo(WorkerSessionState.Active));
        });
    }

    [Test]
    public async Task UT_WPT_007_BootstrapWorker_WhenTokenUnknownInactiveOrWrongEpoch_ReturnsUniformInvitationRejected()
    {
        var handler = new BootstrapWorkerCommandHandler(
            _securityRepo, _protector, _tokenIssuer, _coordinator, _timeProvider, _clientIpProvider);

        var unknownResult = await handler.Handle(new BootstrapWorkerCommand(_protector.GenerateRawToken()), CancellationToken.None);
        var malformedResult = await handler.Handle(new BootstrapWorkerCommand("not-a-43-char-token"), CancellationToken.None);

        _taskA.DeactivateInvitation();
        var inactiveResult = await handler.Handle(new BootstrapWorkerCommand(_rawInvitationToken), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(unknownResult.IsFailure && unknownResult.Error.Code == WorkerPortalErrors.InvitationRejected.Code, Is.True);
            Assert.That(malformedResult.IsFailure && malformedResult.Error.Code == WorkerPortalErrors.InvitationRejected.Code, Is.True);
            Assert.That(inactiveResult.IsFailure && inactiveResult.Error.Code == WorkerPortalErrors.InvitationRejected.Code, Is.True);
            Assert.That(unknownResult.Error.Description, Is.EqualTo(inactiveResult.Error.Description));
        });
    }

    #endregion

    #region UT-WPT-008: Join & Rejoin Input Validators (W2 & W3)

    [Test]
    public void UT_WPT_008_JoinAndRejoinValidators_EnforceTrimmedNameAndPhoneBounds()
    {
        var joinValidator = new JoinWorkerTaskCommandValidator();
        var rejoinValidator = new CreateRejoinRequestCommandValidator();

        var valid = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), "  Nguyen Van A  ", "  0901234567  "));
        var exactMax = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), new string('A', 100), new string('9', 20)));
        var emptyName = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), string.Empty, "0901234567"));
        var whitespaceName = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), "   ", "0901234567"));
        var longName = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), new string('A', 101), "0901234567"));
        var emptyPhone = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), "Nguyen Van A", "   "));
        var longPhone = joinValidator.TestValidate(new JoinWorkerTaskCommand(Guid.NewGuid(), "Nguyen Van A", new string('9', 21)));
        var rejoinBad = rejoinValidator.TestValidate(new CreateRejoinRequestCommand(Guid.Empty, "   ", new string('9', 21)));

        Assert.Multiple(() =>
        {
            valid.ShouldNotHaveAnyValidationErrors();
            exactMax.ShouldNotHaveAnyValidationErrors();
            emptyName.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(WorkerPortalValidationCodes.NameRequired);
            whitespaceName.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(WorkerPortalValidationCodes.NameRequired);
            longName.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(WorkerPortalValidationCodes.NameMaxLength);
            emptyPhone.ShouldHaveValidationErrorFor(x => x.PhoneNumber).WithErrorCode(WorkerPortalValidationCodes.PhoneNumberRequired);
            longPhone.ShouldHaveValidationErrorFor(x => x.PhoneNumber).WithErrorCode(WorkerPortalValidationCodes.PhoneNumberMaxLength);

            rejoinBad.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
            rejoinBad.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(WorkerPortalValidationCodes.NameRequired);
            rejoinBad.ShouldHaveValidationErrorFor(x => x.PhoneNumber).WithErrorCode(WorkerPortalValidationCodes.PhoneNumberMaxLength);
        });
    }

    #endregion

    #region UT-WPT-009 & UT-WPT-010: Join, Replay, Intent Mismatch, Collision & 2+1 Capacity

    [Test]
    public async Task UT_WPT_009_JoinWorkerTask_CreatesWorkerWithoutOccupyingQuota_ReplaysIdempotently_AndRejectsIntentMismatch()
    {
        var bootstrapSid = SeedBootstrapSession(_taskA.Id, "rcpt-join-1");
        _currentUser.SetContext(ActorContext.WorkerJoin(bootstrapSid, _taskA.Id, 1));

        var handler = new JoinWorkerTaskCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        var firstJoin = await handler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "  Nguyen Van A  ", "  0901234567  "), CancellationToken.None);

        Assert.That(firstJoin.IsSuccess, Is.True);
        var createdSession = firstJoin.Value.Session!;

        WorkerPortalLockRequest[] expectedLocks =
        [
            new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, _taskA.Id),
            new WorkerPortalLockRequest(WorkerPortalLockResourceKind.WorkerRegistry, _orchardId)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(firstJoin.Value.Kind, Is.EqualTo(WorkerJoinOutcomeKind.Created));
            Assert.That(createdSession.TaskId, Is.EqualTo(_taskA.Id));
            Assert.That(createdSession.TokenType, Is.EqualTo("Bearer"));
            Assert.That(createdSession.ExpiresAt, Is.EqualTo(_now.AddHours(8)));
            Assert.That(_workerRepo.Workers, Has.Count.EqualTo(1));
            Assert.That(_workerRepo.Workers[0].Name, Is.EqualTo("Nguyen Van A"));
            Assert.That(_workerRepo.Workers[0].PhoneNumber, Is.EqualTo("0901234567"));
            Assert.That(_taskA.AssignedWorkers, Has.Count.EqualTo(1));
            Assert.That(_securityRepo.TaskStates.Single(s => s.CareTaskId == _taskA.Id).InvitationGeneration, Is.EqualTo(1));
            Assert.That(_securityRepo.RejoinRequests, Is.Empty, "Successful join must NOT occupy recovery slots.");
            Assert.That(_historyRepo.Histories.Any(h => h.ActorType == ActorType.WorkerToken && h.ChangedBy is null), Is.True);
            Assert.That(_coordinator.LastAcquiredLocks, Is.EquivalentTo(expectedLocks));
        });

        // Replay with identical trimmed (name, phone) returns original outcome without extending 8h TTL
        _timeProvider.Advance(TimeSpan.FromMinutes(2));
        var replay = await handler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "Nguyen Van A", "0901234567"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(replay.IsSuccess, Is.True);
            Assert.That(replay.Value.Kind, Is.EqualTo(WorkerJoinOutcomeKind.ReplayedSession));
            Assert.That(replay.Value.Session!.AccessToken, Is.EqualTo(createdSession.AccessToken));
            Assert.That(replay.Value.Session.ExpiresAt, Is.EqualTo(createdSession.ExpiresAt));
            Assert.That(_workerRepo.Workers, Has.Count.EqualTo(1));
        });

        // Different name/phone with same WorkerJoin sid -> 409 WorkerPortal.JoinIntentMismatch
        var mismatch = await handler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "Other Name", "0901234567"), CancellationToken.None);
        Assert.That(mismatch.IsFailure && mismatch.Error.Code == WorkerPortalErrors.JoinIntentMismatch.Code, Is.True);
    }

    [Test]
    public async Task UT_WPT_009_JoinWorkerTask_WhenPhoneCollidesOrForeignTask_HandlesRecoveryAndMasking()
    {
        var existingWorker = Worker.Create(_orchardId, "Original Name", "0911222333", _now).Value;
        _workerRepo.Workers.Add(existingWorker);

        var bootstrapSid = SeedBootstrapSession(_taskA.Id, "rcpt-col-1");
        _currentUser.SetContext(ActorContext.WorkerJoin(bootstrapSid, _taskA.Id, 1));

        var handler = new JoinWorkerTaskCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // Collision -> 202 RecoveryPending without overwriting original Worker name
        var collision = await handler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "New Attempt Name", "0911222333"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(collision.IsSuccess, Is.True);
            Assert.That(collision.Value.Kind, Is.EqualTo(WorkerJoinOutcomeKind.RecoveryPending));
            Assert.That(collision.Value.RecoveryReceipt, Is.Not.Null);
            Assert.That(collision.Value.RecoveryReceipt!.Status, Is.EqualTo("Pending"));
            Assert.That(collision.Value.RecoveryReceipt.ExpiresAt, Is.EqualTo(_now.AddMinutes(15)));
            Assert.That(existingWorker.Name, Is.EqualTo("Original Name"), "Collision must not overwrite existing Worker master PII.");
        });

        // Foreign taskId != claim taskId -> 404 CareTask.NotFound
        var foreignJoin = await handler.Handle(new JoinWorkerTaskCommand(Guid.NewGuid(), "X", "0909990000"), CancellationToken.None);
        Assert.That(foreignJoin.IsFailure && foreignJoin.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
    }

    [Test]
    public async Task UT_WPT_010_AdmissionQuota2Plus1_BlocksThirdPublicRecoveryWith429_WhileReservedHoldConvertsToReservedSeat()
    {
        var existingWorker = Worker.Create(_orchardId, "Existing Worker", "0912345678", _now).Value;
        _workerRepo.Workers.Add(existingWorker);

        // Saturate 2 public outstanding recovery slots
        SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "P1", "0900000001");
        SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "P2", "0900000002");

        var publicSid = SeedBootstrapSession(_taskA.Id, "rcpt-pub-3");
        _currentUser.SetContext(ActorContext.WorkerJoin(publicSid, _taskA.Id, 1));

        var joinHandler = new JoinWorkerTaskCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var rejoinHandler = new CreateRejoinRequestCommandHandler(
            _careTaskRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // 3rd public caller cannot claim the 1 Owner-reserved slot -> 429 Common.TooManyRequests
        var joinBlocked = await joinHandler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "P3", "0912345678"), CancellationToken.None);
        var rejoinBlocked = await rejoinHandler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "P3", "0912345678"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(joinBlocked.IsFailure && joinBlocked.Error.Code == "Common.TooManyRequests", Is.True);
            Assert.That(rejoinBlocked.IsFailure && rejoinBlocked.Error.Code == "Common.TooManyRequests", Is.True);
        });

        // Caller holding Owner reservation (O7) is rejected from /join (AdmissionRequiresExplicitRejoin)
        // and converts reservation atomically on /rejoin-requests even when 2 public slots are full
        var reservedSid = SeedBootstrapSession(_taskA.Id, "rcpt-reserved");
        _securityRepo.Reservations.Add(WorkerRejoinAdmissionReservation.Create(
            Guid.NewGuid(), _taskA.Id, 1, "epoch-1", reservedSid, "rcpt-reserved", Guid.NewGuid(), _now, _now.AddMinutes(5)));
        _currentUser.SetContext(ActorContext.WorkerJoin(reservedSid, _taskA.Id, 1));

        var joinWithHold = await joinHandler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "Reserved Worker", "0912345678"), CancellationToken.None);
        Assert.That(joinWithHold.IsFailure && joinWithHold.Error.Code == WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code, Is.True);

        var rejoinWithHold = await rejoinHandler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "Reserved Worker", "0912345678"), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(rejoinWithHold.IsSuccess, Is.True);
            Assert.That(rejoinWithHold.Value.Status, Is.EqualTo("Pending"));
            var createdReq = _securityRepo.RejoinRequests.Single(r => r.Id == rejoinWithHold.Value.RequestId);
            Assert.That(createdReq.SeatClass, Is.EqualTo(WorkerSeatClass.OwnerReserved));
            Assert.That(_securityRepo.Reservations.Single().State, Is.EqualTo(WorkerReservationState.Consumed));
        });
    }

    #endregion

    #region UT-WPT-011..015: Explicit Rejoin, Purpose Segregation, Poll & Redeem

    [Test]
    public async Task UT_WPT_011_CreateRejoinRequest_Issues202RecoveryReceiptAndReplaysWithoutIssuingWorkerTaskJwt()
    {
        var sid = SeedBootstrapSession(_taskA.Id, "rcpt-exp-1");
        _currentUser.SetContext(ActorContext.WorkerJoin(sid, _taskA.Id, 1));

        var handler = new CreateRejoinRequestCommandHandler(
            _careTaskRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        var res = await handler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "  Tran C  ", "  0988111222  "), CancellationToken.None);
        var replay = await handler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "Tran C", "0988111222"), CancellationToken.None);
        var mismatch = await handler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "Other", "0988111222"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(res.IsSuccess, Is.True);
            Assert.That(res.Value.Status, Is.EqualTo("Pending"));
            Assert.That(res.Value.ExpiresAt, Is.EqualTo(_now.AddMinutes(15)));
            Assert.That(res.Value.PollUrl, Is.EqualTo($"/api/worker-portal/tasks/{_taskA.Id}/rejoin-requests/{res.Value.RequestId}"));
            Assert.That(res.Value.AccessToken, Does.Contain("WorkerRecovery"));
            Assert.That(res.Value.AccessToken, Does.Not.Contain("WorkerTask"));

            Assert.That(replay.IsSuccess, Is.True);
            Assert.That(replay.Value.RequestId, Is.EqualTo(res.Value.RequestId));
            Assert.That(replay.Value.AccessToken, Is.EqualTo(res.Value.AccessToken));
            Assert.That(_securityRepo.RejoinRequests, Has.Count.EqualTo(1));

            Assert.That(mismatch.IsFailure && mismatch.Error.Code == WorkerPortalErrors.JoinIntentMismatch.Code, Is.True);
        });
    }

    [Test]
    public async Task UT_WPT_012_UT_WPT_013_PrincipalPurposeSegregation_RejectsWrongSchemeWithCredentialRejected()
    {
        var bootstrapSid = SeedBootstrapSession(_taskA.Id, "rcpt-seg");
        var req = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Seg", "0901111111");
        var recoverySid = Guid.NewGuid();
        var workerSid = Guid.NewGuid();
        var workerId = Guid.NewGuid();

        var joinHandler = new JoinWorkerTaskCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var rejoinHandler = new CreateRejoinRequestCommandHandler(
            _careTaskRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var pollHandler = new PollWorkerRecoveryQueryHandler(_securityRepo, _currentUser, _timeProvider);
        var redeemHandler = new RedeemWorkerRecoveryCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // UT-WPT-012: WorkerJoin cannot call recovery poll/redeem; WorkerTask cannot call Join/Rejoin
        _currentUser.SetContext(ActorContext.WorkerJoin(bootstrapSid, _taskA.Id, 1));
        var joinPolling = await pollHandler.Handle(new PollWorkerRecoveryQuery(_taskA.Id, req.Id), CancellationToken.None);
        var joinRedeeming = await redeemHandler.Handle(new RedeemWorkerRecoveryCommand(_taskA.Id, req.Id), CancellationToken.None);

        _currentUser.SetContext(ActorContext.WorkerTask(workerId, workerSid, _taskA.Id, 1));
        var taskJoining = await joinHandler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "A", "0901"), CancellationToken.None);
        var taskRejoining = await rejoinHandler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "A", "0901"), CancellationToken.None);

        // UT-WPT-013: WorkerRecovery cannot call Join or CreateRejoinRequest
        _currentUser.SetContext(ActorContext.WorkerRecovery(recoverySid, req.Id, _taskA.Id, 1));
        var recoveryJoining = await joinHandler.Handle(new JoinWorkerTaskCommand(_taskA.Id, "A", "0901"), CancellationToken.None);
        var recoveryRejoining = await rejoinHandler.Handle(new CreateRejoinRequestCommand(_taskA.Id, "A", "0901"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(joinPolling.IsFailure && joinPolling.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(joinRedeeming.IsFailure && joinRedeeming.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(taskJoining.IsFailure && taskJoining.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(taskRejoining.IsFailure && taskRejoining.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(recoveryJoining.IsFailure && recoveryJoining.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(recoveryRejoining.IsFailure && recoveryRejoining.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
        });
    }

    [Test]
    public async Task UT_WPT_014_PollWorkerRecovery_ReturnsStatusWithoutExtendingTtlOrLeakingOtherRequests()
    {
        var req = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Worker Poll", "0901234567");
        var sid = SeedRecoverySession(_taskA.Id, req.Id);
        _currentUser.SetContext(ActorContext.WorkerRecovery(sid, req.Id, _taskA.Id, 1));

        var handler = new PollWorkerRecoveryQueryHandler(_securityRepo, _currentUser, _timeProvider);
        _timeProvider.Advance(TimeSpan.FromMinutes(3));

        var result = await handler.Handle(new PollWorkerRecoveryQuery(_taskA.Id, req.Id), CancellationToken.None);
        var wrongReq = await handler.Handle(new PollWorkerRecoveryQuery(_taskA.Id, Guid.NewGuid()), CancellationToken.None);
        var foreignTask = await handler.Handle(new PollWorkerRecoveryQuery(Guid.NewGuid(), req.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RequestId, Is.EqualTo(req.Id));
            Assert.That(result.Value.Status, Is.EqualTo("Pending"));
            Assert.That(result.Value.ExpiresAt, Is.EqualTo(_now.AddMinutes(15)), "Poll must never extend TTL.");

            Assert.That(wrongReq.IsFailure && wrongReq.Error.Code == WorkerPortalErrors.RequestNotFound.Code, Is.True);
            Assert.That(foreignTask.IsFailure && foreignTask.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RedeemWorkerRecovery_AtCredentialExpiry_RejectsActiveAndConsumedSessions(bool consumeBeforeExpiry)
    {
        var worker = Worker.Create(_orchardId, "Rejoin Worker", "0909888777", _now).Value;
        _workerRepo.Workers.Add(worker);
        var request = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Rejoin Worker", "0909888777");
        var sid = SeedRecoverySession(_taskA.Id, request.Id);
        request.Approve(worker.Id, Guid.NewGuid(), _now);
        _currentUser.SetContext(ActorContext.WorkerRecovery(sid, request.Id, _taskA.Id, 1));
        var handler = new RedeemWorkerRecoveryCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var command = new RedeemWorkerRecoveryCommand(_taskA.Id, request.Id);

        if (consumeBeforeExpiry)
        {
            _timeProvider.Advance(TimeSpan.FromMinutes(15).Subtract(TimeSpan.FromTicks(1)));
            Assert.That((await handler.Handle(command, CancellationToken.None)).IsSuccess, Is.True);
            _timeProvider.Advance(TimeSpan.FromTicks(1));
        }
        else
        {
            _timeProvider.Advance(TimeSpan.FromMinutes(15));
        }

        var sessions = _securityRepo.Sessions.Count;
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.CredentialRejected.Code));
            Assert.That(_securityRepo.Sessions, Has.Count.EqualTo(sessions));
            Assert.That(request.State, Is.EqualTo(consumeBeforeExpiry
                ? WorkerRejoinRequestState.Redeemed
                : WorkerRejoinRequestState.Approved));
        });
    }

    [Test]
    public async Task UT_WPT_015_RedeemWorkerRecovery_RedeemsApprovedGrantOnce_ReplaysIdempotently_AndEnforcesBodyNotAllowed()
    {
        var validator = new RedeemWorkerRecoveryCommandValidator();
        var bodyRejected = validator.TestValidate(new RedeemWorkerRecoveryCommand(Guid.NewGuid(), Guid.NewGuid(), HasNonEmptyBody: true));
        bodyRejected.ShouldHaveValidationErrorFor(x => x.HasNonEmptyBody)
            .WithErrorCode(WorkerPortalValidationCodes.BodyNotAllowed);

        var worker = Worker.Create(_orchardId, "Rejoin Worker", "0909888777", _now).Value;
        _workerRepo.Workers.Add(worker);

        var pendingReq = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Rejoin Worker", "0909888777");
        var pendingSid = SeedRecoverySession(_taskA.Id, pendingReq.Id);

        var deniedReq = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Denied Worker", "0909888778");
        var deniedSid = SeedRecoverySession(_taskA.Id, deniedReq.Id);
        deniedReq.Deny(Guid.NewGuid(), _now);

        var approvedReq = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Rejoin Worker", "0909888777");
        var approvedSid = SeedRecoverySession(_taskA.Id, approvedReq.Id);
        approvedReq.Approve(worker.Id, Guid.NewGuid(), _now);

        var competingApprovedReq = SeedPendingRejoinRequest(_taskA.Id, WorkerSeatClass.Public, "Rejoin Worker", "0909888777");
        competingApprovedReq.Approve(worker.Id, Guid.NewGuid(), _now);

        var priorSession = WorkerPortalSession.CreateWorkerTask(
            Guid.NewGuid(), _taskA.Id, worker.Id, Guid.NewGuid(), 1, "epoch-1", "task-kid-v2", Guid.NewGuid(), _now, _now.AddHours(8));
        _securityRepo.Sessions.Add(priorSession);

        var handler = new RedeemWorkerRecoveryCommandHandler(
            _careTaskRepo, _workerRepo, _securityRepo, _historyRepo, _tokenIssuer, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // Pending -> 409 WorkerPortal.RejoinNotReady
        _currentUser.SetContext(ActorContext.WorkerRecovery(pendingSid, pendingReq.Id, _taskA.Id, 1));
        var pendingRes = await handler.Handle(new RedeemWorkerRecoveryCommand(_taskA.Id, pendingReq.Id), CancellationToken.None);
        Assert.That(pendingRes.IsFailure && pendingRes.Error.Code == WorkerPortalErrors.RejoinNotReady.Code, Is.True);

        // Denied -> 409 WorkerPortal.RejoinDenied
        _currentUser.SetContext(ActorContext.WorkerRecovery(deniedSid, deniedReq.Id, _taskA.Id, 1));
        var deniedRes = await handler.Handle(new RedeemWorkerRecoveryCommand(_taskA.Id, deniedReq.Id), CancellationToken.None);
        Assert.That(deniedRes.IsFailure && deniedRes.Error.Code == WorkerPortalErrors.RejoinDenied.Code, Is.True);

        // Approved -> 201 Created WorkerTask JWT (8h absolute), revokes old session & invalidates competing grant
        _currentUser.SetContext(ActorContext.WorkerRecovery(approvedSid, approvedReq.Id, _taskA.Id, 1));
        var redeemRes = await handler.Handle(new RedeemWorkerRecoveryCommand(_taskA.Id, approvedReq.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(redeemRes.IsSuccess, Is.True);
            Assert.That(redeemRes.Value.IsReplay, Is.False);
            Assert.That(redeemRes.Value.Session.WorkerId, Is.EqualTo(worker.Id));
            Assert.That(redeemRes.Value.Session.ExpiresAt, Is.EqualTo(_now.AddHours(8)));
            Assert.That(redeemRes.Value.Session.AccessToken, Does.Contain("WorkerTask"));
            Assert.That(approvedReq.State, Is.EqualTo(WorkerRejoinRequestState.Redeemed));
            Assert.That(approvedReq.EffectiveTerminalAt, Is.EqualTo(_now));
            Assert.That(approvedReq.PiiDeleteDueAt, Is.EqualTo(_now.AddDays(7)));
            Assert.That(priorSession.State, Is.EqualTo(WorkerSessionState.Revoked));
            Assert.That(competingApprovedReq.State, Is.EqualTo(WorkerRejoinRequestState.Invalidated));
        });

        // Replay within expiry returns identical session without extending 8h TTL
        _timeProvider.Advance(TimeSpan.FromMinutes(2));
        var replayRes = await handler.Handle(new RedeemWorkerRecoveryCommand(_taskA.Id, approvedReq.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(replayRes.IsSuccess, Is.True);
            Assert.That(replayRes.Value.IsReplay, Is.True);
            Assert.That(replayRes.Value.Session.AccessToken, Is.EqualTo(redeemRes.Value.Session.AccessToken));
            Assert.That(replayRes.Value.Session.ExpiresAt, Is.EqualTo(redeemRes.Value.Session.ExpiresAt));
        });
    }

    #endregion

    private Guid SeedBootstrapSession(Guid taskId, string receiptId)
    {
        var sid = Guid.NewGuid();
        _securityRepo.Sessions.Add(WorkerPortalSession.CreateWorkerJoin(
            sid, taskId, 1, "epoch-1", receiptId, "join-kid-v2", Guid.NewGuid(), _now, _now.AddMinutes(5)));
        return sid;
    }

    private Guid SeedRecoverySession(Guid taskId, Guid requestId)
    {
        var sid = Guid.NewGuid();
        _securityRepo.Sessions.Add(WorkerPortalSession.CreateWorkerRecovery(
            sid, taskId, requestId, 1, "epoch-1", "recovery-kid-v2", Guid.NewGuid(), _now, _now.AddMinutes(15)));
        return sid;
    }

    private WorkerRejoinRequest SeedPendingRejoinRequest(Guid taskId, WorkerSeatClass seatClass, string name, string phone)
    {
        var req = WorkerRejoinRequest.Create(
            Guid.NewGuid(),
            taskId,
            1,
            "epoch-1",
            Guid.NewGuid(),
            seatClass,
            reservationId: null,
            requestedName: name,
            requestedPhone: phone,
            issuedRecoveryKid: "recovery-kid-v2",
            recoveryJti: Guid.NewGuid(),
            createdAt: _now,
            expiresAt: _now.AddMinutes(15));
        _securityRepo.RejoinRequests.Add(req);
        return req;
    }

    private sealed class FakeWorkerCurrentUser(ActorContext initialContext) : ICurrentUser
    {
        private ActorContext _context = initialContext;

        public void SetContext(ActorContext context) => _context = context;

        public Guid Id => _context is UserActorContext u ? u.UserId : throw new InvalidOperationException("Worker principal has no User Id.");
        public Guid? IdOrNull => _context is UserActorContext u ? u.UserId : null;
        public Guid SessionId => _context.SessionId;
        public ActorContext ActorContext => _context;
        public bool IsInRole(string role) => false;
    }

    private sealed class FakeWorkerRepository : IWorkerRepository
    {
        public List<Worker> Workers { get; } = [];

        public Task<Worker?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(Workers.FirstOrDefault(w => w.Id == id));

        public Task<Worker?> GetByPhoneNumberAsync(Guid memberOrchardId, string phoneNumber, CancellationToken ct = default)
            => Task.FromResult(Workers.FirstOrDefault(w => w.MemberOrchardId == memberOrchardId && w.PhoneNumber == phoneNumber));

        public Task<bool> ExistsByPhoneNumberAsync(Guid memberOrchardId, string phoneNumber, CancellationToken ct = default)
            => Task.FromResult(Workers.Any(w => w.MemberOrchardId == memberOrchardId && w.PhoneNumber == phoneNumber));

        public Task AddAsync(Worker worker, CancellationToken ct = default)
        {
            Workers.Add(worker);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWorkerInvitationProtector : IWorkerInvitationProtector
    {
        public string GenerateRawToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(32);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public string HashToken(string rawToken)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        public string ProtectToken(Guid taskId, int generation, string rawToken)
            => $"prot:{taskId:N}:{generation}:{rawToken}";

        public string? UnprotectToken(Guid taskId, int generation, string protectedToken)
            => protectedToken;

        public string BuildInvitationUrl(string rawToken)
            => $"https://portal.hqscare.local/worker/join?token={rawToken}";
    }

    private sealed class FakeWorkerTokenIssuer(TimeProvider timeProvider) : IWorkerTokenIssuer
    {
        public WorkerIssuedToken IssueWorkerJoinToken(Guid sessionId, Guid taskId, int generation, string restoreEpoch)
            => new($"WorkerJoin.{sessionId:N}.{taskId:N}.{generation}", timeProvider.GetUtcNow().AddMinutes(5), "join-kid-v2", Guid.NewGuid());

        public WorkerIssuedToken IssueWorkerRecoveryToken(Guid sessionId, Guid requestId, Guid taskId, int generation, string restoreEpoch)
            => new($"WorkerRecovery.{sessionId:N}.{requestId:N}.{generation}", timeProvider.GetUtcNow().AddMinutes(15), "recovery-kid-v2", Guid.NewGuid());

        public WorkerIssuedToken IssueWorkerTaskToken(Guid workerId, Guid sessionId, Guid taskId, int generation, string restoreEpoch)
            => new($"WorkerTask.{sessionId:N}.{workerId:N}.{taskId:N}.{generation}", timeProvider.GetUtcNow().AddHours(8), "task-kid-v2", Guid.NewGuid());
    }

    private sealed class FakeWorkerSecurityRepository(DateTimeOffset utcNow) : IWorkerSecurityRepository
    {
        public WorkerSecurityRoot SecurityRoot { get; } = WorkerSecurityRoot.Create("dep-test", "epoch-1", utcNow);
        public List<CareTask> Tasks { get; } = [];
        public List<WorkerTaskSecurityState> TaskStates { get; } = [];
        public List<WorkerPortalSession> Sessions { get; } = [];
        public List<WorkerRejoinAdmissionReservation> Reservations { get; } = [];
        public List<WorkerRejoinRequest> RejoinRequests { get; } = [];

        public Task<WorkerSecurityRoot> GetSecurityRootAsync(CancellationToken ct = default)
            => Task.FromResult(SecurityRoot);

        public Task<WorkerTaskSecurityState?> GetTaskSecurityStateAsync(Guid taskId, CancellationToken ct = default)
            => Task.FromResult(TaskStates.FirstOrDefault(s => s.CareTaskId == taskId));

        public Task AddTaskSecurityStateAsync(WorkerTaskSecurityState state, CancellationToken ct = default)
        {
            TaskStates.Add(state);
            return Task.CompletedTask;
        }

        public Task<CareTask?> FindTaskByInvitationTokenHashAsync(string tokenHash, CancellationToken ct = default)
            => Task.FromResult(Tasks.FirstOrDefault(t => string.Equals(t.InvitationTokenHash, tokenHash, StringComparison.Ordinal)));

        public Task<WorkerPortalSession?> GetSessionByIdAsync(Guid sessionId, CancellationToken ct = default)
            => Task.FromResult(Sessions.FirstOrDefault(s => s.Id == sessionId));

        public Task<WorkerPortalSession?> GetSessionByAdmissionReceiptAsync(Guid taskId, string admissionReceiptId, CancellationToken ct = default)
            => Task.FromResult(Sessions.FirstOrDefault(s =>
                s.CareTaskId == taskId && string.Equals(s.AdmissionReceiptId, admissionReceiptId, StringComparison.Ordinal)));

        public Task AddSessionAsync(WorkerPortalSession session, CancellationToken ct = default)
        {
            Sessions.Add(session);
            return Task.CompletedTask;
        }

        public Task<WorkerRejoinAdmissionReservation?> GetReservationByReceiptAsync(Guid taskId, string admissionReceiptId, CancellationToken ct = default)
            => Task.FromResult(Reservations.FirstOrDefault(r =>
                r.CareTaskId == taskId && string.Equals(r.AdmissionReceiptId, admissionReceiptId, StringComparison.Ordinal)));

        public Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByTaskAsync(Guid taskId, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.FromResult(Reservations.FirstOrDefault(r =>
                r.CareTaskId == taskId && r.State == WorkerReservationState.Reserved && r.ExpiresAt > nowUtc));

        public Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByBootstrapSidAsync(Guid taskId, Guid bootstrapSid, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.FromResult(Reservations.FirstOrDefault(r =>
                r.CareTaskId == taskId && r.BootstrapSessionId == bootstrapSid && r.State == WorkerReservationState.Reserved && r.ExpiresAt > nowUtc));

        public Task AddReservationAsync(WorkerRejoinAdmissionReservation reservation, CancellationToken ct = default)
        {
            Reservations.Add(reservation);
            return Task.CompletedTask;
        }

        public Task<WorkerRejoinRequest?> GetRejoinRequestByIdAsync(Guid taskId, Guid requestId, CancellationToken ct = default)
            => Task.FromResult(RejoinRequests.FirstOrDefault(r => r.CareTaskId == taskId && r.Id == requestId));

        public Task<WorkerRejoinRequest?> GetRejoinRequestForUpdateAsync(Guid taskId, Guid requestId, byte[] originalRowVersion, CancellationToken ct = default)
            => Task.FromResult(RejoinRequests.FirstOrDefault(r => r.CareTaskId == taskId && r.Id == requestId));

        public Task<WorkerRejoinRequest?> GetRejoinRequestByBootstrapSidAsync(Guid taskId, int generation, Guid bootstrapSid, CancellationToken ct = default)
            => Task.FromResult(RejoinRequests.FirstOrDefault(r =>
                r.CareTaskId == taskId && r.InvitationGeneration == generation && r.RequesterBootstrapSid == bootstrapSid));

        public Task<int> CountActivePublicRecoveryOccupancyAsync(Guid taskId, int generation, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.FromResult(RejoinRequests.Count(r =>
                r.CareTaskId == taskId &&
                r.InvitationGeneration == generation &&
                r.SeatClass == WorkerSeatClass.Public &&
                r.State is WorkerRejoinRequestState.Pending or WorkerRejoinRequestState.Approved &&
                r.ExpiresAt > nowUtc));

        public Task<bool> HasActiveReservedSeatOccupancyAsync(Guid taskId, int generation, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.FromResult(
                Reservations.Any(r => r.CareTaskId == taskId && r.InvitationGeneration == generation && r.State == WorkerReservationState.Reserved && r.ExpiresAt > nowUtc)
                || RejoinRequests.Any(r =>
                    r.CareTaskId == taskId &&
                    r.InvitationGeneration == generation &&
                    r.SeatClass == WorkerSeatClass.OwnerReserved &&
                    r.State is WorkerRejoinRequestState.Pending or WorkerRejoinRequestState.Approved &&
                    r.ExpiresAt > nowUtc));

        public Task AddRejoinRequestAsync(WorkerRejoinRequest request, CancellationToken ct = default)
        {
            RejoinRequests.Add(request);
            return Task.CompletedTask;
        }

        public Task InvalidateGenerationCredentialsAsync(Guid taskId, int generation, DateTimeOffset nowUtc, string reason, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task RevokeWorkerTaskSessionsForWorkerAsync(Guid taskId, Guid workerId, DateTimeOffset nowUtc, string reason, CancellationToken ct = default)
        {
            foreach (var session in Sessions.Where(s =>
                s.CareTaskId == taskId && s.WorkerId == workerId && s.Purpose == WorkerPortalPurpose.WorkerTask && s.State == WorkerSessionState.Active))
            {
                session.Revoke(nowUtc, reason);
            }

            return Task.CompletedTask;
        }

        public Task InvalidateCompetingApprovedGrantsAsync(Guid taskId, int generation, Guid workerId, Guid redeemedRequestId, DateTimeOffset nowUtc, CancellationToken ct = default)
        {
            foreach (var req in RejoinRequests.Where(r =>
                r.CareTaskId == taskId && r.InvitationGeneration == generation && r.SelectedWorkerId == workerId &&
                r.Id != redeemedRequestId && r.State == WorkerRejoinRequestState.Approved))
            {
                req.Invalidate(nowUtc);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeWorkerPortalCoordinator : IWorkerPortalCoordinator
    {
        public IReadOnlyList<WorkerPortalLockRequest> LastAcquiredLocks { get; private set; } = [];

        public async Task<Result<T>> ExecuteAsync<T>(
            IReadOnlyList<WorkerPortalLockRequest> locks,
            Func<CancellationToken, Task<Result<T>>> action,
            CancellationToken ct = default)
        {
            LastAcquiredLocks = locks;
            return await action(ct);
        }
    }
}
