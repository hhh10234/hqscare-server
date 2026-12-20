using System.Security.Cryptography;
using System.Text;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Commands.ApproveWorkerRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerInvitation;
using HQSCare.Application.Features.WorkerPortal.Commands.DenyWorkerRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;
using HQSCare.Application.Features.WorkerPortal.Commands.RevokeWorkerInvitation;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerInvitation;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.UnitTests.Features.WorkerPortal;

/// <summary>
/// Unit tests for Owner Worker Portal invitation and rejoin management (O1-O7).
/// Covers UT-WPT-001..005, UT-WPT-040, and O5-O7 validator/domain/handler contracts per SPEC §3, §5, §6.
/// </summary>
[TestFixture]
public sealed class OwnerWorkerInvitationAndRejoinTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _initialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string _initialRowVersionBase64 = RowVersionHelper.ToBase64(_initialRowVersion);
    private static readonly byte[] _requestRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly string _requestRowVersionBase64 = RowVersionHelper.ToBase64(_requestRowVersion);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeWorkerRepository _workerRepo = null!;
    private FakeWorkerSecurityRepository _securityRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeWorkerInvitationProtector _protector = null!;
    private FakeWorkerPortalCoordinator _coordinator = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    private Guid _ownerAlphaId;
    private Guid _ownerBetaId;
    private MemberOrchard _orchardAlpha = null!;
    private MemberOrchard _orchardBeta = null!;
    private Zone _zoneAlpha = null!;
    private CareTask _workerTask = null!;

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
        _ownerAlphaId = Guid.NewGuid();
        _ownerBetaId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerAlphaId, Guid.NewGuid(), [Roles.OrchardOwner]);
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("198.51.100.10");

        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _workerRepo = new FakeWorkerRepository();
        _securityRepo = new FakeWorkerSecurityRepository(_now);
        _historyRepo = new FakeChangeHistoryRepository();
        _protector = new FakeWorkerInvitationProtector();
        _coordinator = new FakeWorkerPortalCoordinator();

        _orchardAlpha = MemberOrchard.Create("Orchard Alpha", "Ben Tre", ownerId: _ownerAlphaId);
        _orchardBeta = MemberOrchard.Create("Orchard Beta", "Tien Giang", ownerId: _ownerBetaId);
        _orchardRepo.Orchards.Add(_orchardAlpha);
        _orchardRepo.Orchards.Add(_orchardBeta);

        _zoneAlpha = Zone.Create(_orchardAlpha.Id, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _workerTask = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        FakeCareTaskRepository.SetRowVersion(_workerTask, _initialRowVersion);
        _careTaskRepo.Tasks.Add(_workerTask);
    }

    private static CareTask CreateTask(Guid orchardId, Zone zone, CareTaskExecutionMethod method)
    {
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, lifecycle.Id, sStage.Id,
            "Season 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", _today.AddDays(30)).Value;

        return CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            method,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone).Value;
    }

    #region UT-WPT-001: Owner Invitation Validators (O1 & O3)

    [Test]
    public void UT_WPT_001_CreateWorkerInvitationCommandValidator_ValidatesTaskIdAnd8ByteRowVersion()
    {
        var validator = new CreateWorkerInvitationCommandValidator();

        var valid = validator.TestValidate(new CreateWorkerInvitationCommand(Guid.NewGuid(), "AQIDBAUGBwg="));
        var emptyId = validator.TestValidate(new CreateWorkerInvitationCommand(Guid.Empty, "AQIDBAUGBwg="));
        var nullVersion = validator.TestValidate(new CreateWorkerInvitationCommand(Guid.NewGuid(), null!));
        var invalidBase64 = validator.TestValidate(new CreateWorkerInvitationCommand(Guid.NewGuid(), "invalid-base64"));
        var wrongLength = validator.TestValidate(new CreateWorkerInvitationCommand(Guid.NewGuid(), "AQID"));

        Assert.Multiple(() =>
        {
            valid.ShouldNotHaveAnyValidationErrors();
            emptyId.ShouldHaveValidationErrorFor(x => x.TaskId)
                .WithErrorCode(CareTaskValidationCodes.IdRequired);
            nullVersion.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            invalidBase64.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
            wrongLength.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
        });
    }

    [Test]
    public void UT_WPT_001_RevokeWorkerInvitationCommandValidator_ValidatesTaskIdAnd8ByteRowVersion()
    {
        var validator = new RevokeWorkerInvitationCommandValidator();

        var valid = validator.TestValidate(new RevokeWorkerInvitationCommand(Guid.NewGuid(), "AQIDBAUGBwg="));
        var emptyVersion = validator.TestValidate(new RevokeWorkerInvitationCommand(Guid.NewGuid(), "   "));
        var shortVersion = validator.TestValidate(new RevokeWorkerInvitationCommand(Guid.NewGuid(), "AQIDBAU="));

        Assert.Multiple(() =>
        {
            valid.ShouldNotHaveAnyValidationErrors();
            emptyVersion.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            shortVersion.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
        });
    }

    #endregion

    #region UT-WPT-002: Create & Get Worker Invitation (O1 & O2)

    [Test]
    public async Task UT_WPT_002_CreateAndGetWorkerInvitation_CreatesActiveInvitationAndReplaysWithoutRotatingGeneration()
    {
        var createHandler = new CreateWorkerInvitationCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _protector, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var getHandler = new GetWorkerInvitationQueryHandler(
            _careTaskRepo, new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _securityRepo, _protector, _currentUser);

        // Before creation, GET returns 404 WorkerPortal.InvitationNotFound
        var beforeGet = await getHandler.Handle(new GetWorkerInvitationQuery(_workerTask.Id), CancellationToken.None);
        Assert.That(beforeGet.IsFailure, Is.True);
        Assert.That(beforeGet.Error.Code, Is.EqualTo(WorkerPortalErrors.InvitationNotFound.Code));

        // 1st POST creates new active invitation (Generation = 1)
        var firstCreate = await createHandler.Handle(
            new CreateWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);

        Assert.That(firstCreate.IsSuccess, Is.True);
        var createdDto = firstCreate.Value.Invitation;
        var storedHash = _workerTask.InvitationTokenHash;
        var storedProtected = _workerTask.InvitationProtectedToken;

        Assert.Multiple(() =>
        {
            Assert.That(firstCreate.Value.IsNewlyCreated, Is.True);
            Assert.That(createdDto.TaskId, Is.EqualTo(_workerTask.Id));
            Assert.That(createdDto.Generation, Is.EqualTo(1));
            Assert.That(createdDto.InvitationActive, Is.True);
            Assert.That(createdDto.InvitationUrl, Is.Not.Null.And.Not.Empty);
            Assert.That(storedHash, Is.Not.Null.And.Not.Empty);
            Assert.That(storedProtected, Is.Not.Null.And.Not.Empty);
            Assert.That(createdDto.InvitationUrl, Does.Not.Contain(storedHash!));
            Assert.That(_workerTask.IsInvitationActive, Is.True);
            Assert.That(_securityRepo.TaskStates.Single(s => s.CareTaskId == _workerTask.Id).InvitationGeneration, Is.EqualTo(1));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(_historyRepo.Histories[0].ChangedBy, Is.EqualTo(_ownerAlphaId));
        });

        // 2nd POST when active returns same invitation without rotating generation or altering digest
        var secondCreate = await createHandler.Handle(
            new CreateWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(secondCreate.IsSuccess, Is.True);
            Assert.That(secondCreate.Value.IsNewlyCreated, Is.False);
            Assert.That(secondCreate.Value.Invitation.Generation, Is.EqualTo(1));
            Assert.That(secondCreate.Value.Invitation.InvitationUrl, Is.EqualTo(createdDto.InvitationUrl));
            Assert.That(_workerTask.InvitationTokenHash, Is.EqualTo(storedHash));
            Assert.That(_workerTask.InvitationProtectedToken, Is.EqualTo(storedProtected));
        });

        // GET returns same active invitation without mutation
        var afterGet = await getHandler.Handle(new GetWorkerInvitationQuery(_workerTask.Id), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(afterGet.IsSuccess, Is.True);
            Assert.That(afterGet.Value.Generation, Is.EqualTo(1));
            Assert.That(afterGet.Value.InvitationActive, Is.True);
            Assert.That(afterGet.Value.InvitationUrl, Is.EqualTo(createdDto.InvitationUrl));
        });
    }

    #endregion

    #region UT-WPT-003: Revoke Worker Invitation (O3)

    [Test]
    public async Task UT_WPT_003_RevokeWorkerInvitation_DeactivatesIdempotentlyAndDetectsStaleRowVersion()
    {
        var createHandler = new CreateWorkerInvitationCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _protector, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);
        var revokeHandler = new RevokeWorkerInvitationCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        await createHandler.Handle(new CreateWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);

        // Stale rowVersion fails with Common.ConcurrencyConflict
        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);
        var staleResult = await revokeHandler.Handle(
            new RevokeWorkerInvitationCommand(_workerTask.Id, staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_workerTask.IsInvitationActive, Is.True);
        });

        // Active revoke succeeds and invalidates generation credentials
        var revokeResult = await revokeHandler.Handle(
            new RevokeWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(revokeResult.IsSuccess, Is.True);
            Assert.That(revokeResult.Value.TaskId, Is.EqualTo(_workerTask.Id));
            Assert.That(revokeResult.Value.InvitationActive, Is.False);
            Assert.That(_workerTask.IsInvitationActive, Is.False);
            Assert.That(_securityRepo.InvalidatedTaskGenerations, Does.Contain((_workerTask.Id, 1)));
        });

        // Repeating revoke when already inactive with matching rowVersion succeeds idempotently without spinning generation
        var generationBefore = _securityRepo.TaskStates.Single(s => s.CareTaskId == _workerTask.Id).InvitationGeneration;
        var replayResult = await revokeHandler.Handle(
            new RevokeWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(replayResult.IsSuccess, Is.True);
            Assert.That(replayResult.Value.InvitationActive, Is.False);
            Assert.That(_securityRepo.TaskStates.Single(s => s.CareTaskId == _workerTask.Id).InvitationGeneration, Is.EqualTo(generationBefore));
        });
    }

    #endregion

    #region UT-WPT-004: Domain CareTask Lifecycle Guards on Invitation Generation

    [Test]
    public void UT_WPT_004_CareTaskActivateInvitation_PermitsScheduledAndInProgressWorkerTasks_RejectsTerminalAndPersonal()
    {
        var scheduled = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        var inProgress = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        inProgress.Start(_now);

        var completed = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        completed.Start(_now);
        completed.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Done", Guid.NewGuid());

        var verified = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        verified.Start(_now);
        verified.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Done", Guid.NewGuid());
        verified.Verify(_ownerAlphaId, _ownerAlphaId, _now.AddMinutes(10));

        var cancelled = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Worker);
        cancelled.Cancel("No longer needed", _now);

        var personal = CreateTask(_orchardAlpha.Id, _zoneAlpha, CareTaskExecutionMethod.Personal);

        var resScheduled = scheduled.ActivateInvitation("hash-1", "prot-1");
        var resInProgress = inProgress.ActivateInvitation("hash-2", "prot-2");
        var resCompleted = completed.ActivateInvitation("hash-3", "prot-3");
        var resVerified = verified.ActivateInvitation("hash-4", "prot-4");
        var resCancelled = cancelled.ActivateInvitation("hash-5", "prot-5");
        var resPersonal = personal.ActivateInvitation("hash-6", "prot-6");

        Assert.Multiple(() =>
        {
            Assert.That(resScheduled.IsSuccess, Is.True);
            Assert.That(scheduled.IsInvitationActive, Is.True);
            Assert.That(resInProgress.IsSuccess, Is.True);
            Assert.That(inProgress.IsInvitationActive, Is.True);

            Assert.That(resCompleted.IsFailure, Is.True);
            Assert.That(resCompleted.Error.Code, Is.EqualTo(CareTaskErrors.InvitationNotAllowed.Code));
            Assert.That(resVerified.IsFailure, Is.True);
            Assert.That(resVerified.Error.Code, Is.EqualTo(CareTaskErrors.InvitationNotAllowed.Code));
            Assert.That(resCancelled.IsFailure, Is.True);
            Assert.That(resCancelled.Error.Code, Is.EqualTo(CareTaskErrors.InvitationNotAllowed.Code));
            Assert.That(resPersonal.IsFailure, Is.True);
            Assert.That(resPersonal.Error.Code, Is.EqualTo(CareTaskErrors.InvitationNotAllowed.Code));
        });
    }

    #endregion

    #region UT-WPT-005: Multi-Tenancy Masking Across Owner Endpoints

    [Test]
    public async Task UT_WPT_005_OwnerHandlers_WhenCallerIsForeignOrchardOwner_Return404CareTaskNotFound()
    {
        var foreignUser = new FakeCurrentUser(_ownerBetaId, Guid.NewGuid(), [Roles.OrchardOwner]);

        var getInvitation = new GetWorkerInvitationQueryHandler(_careTaskRepo, new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _securityRepo, _protector, foreignUser);
        var createInvitation = new CreateWorkerInvitationCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _protector, _coordinator,
            foreignUser, _timeProvider, _clientIpProvider);
        var revokeInvitation = new RevokeWorkerInvitationCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            foreignUser, _timeProvider, _clientIpProvider);
        var getQueue = new GetOwnerRejoinRequestsQueryHandler(
            _careTaskRepo, new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, new FakeWorkerPortalQueries(_securityRepo), foreignUser, _timeProvider);
        var approve = new ApproveWorkerRejoinRequestCommandHandler(
            _careTaskRepo, _orchardRepo, _workerRepo, _securityRepo, _historyRepo, _coordinator,
            foreignUser, _timeProvider, _clientIpProvider);
        var deny = new DenyWorkerRejoinRequestCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            foreignUser, _timeProvider, _clientIpProvider);
        var reserve = new ReserveWorkerRejoinAdmissionCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            foreignUser, _timeProvider, _clientIpProvider);

        var r1 = await getInvitation.Handle(new GetWorkerInvitationQuery(_workerTask.Id), CancellationToken.None);
        var r2 = await createInvitation.Handle(new CreateWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);
        var r3 = await revokeInvitation.Handle(new RevokeWorkerInvitationCommand(_workerTask.Id, _initialRowVersionBase64), CancellationToken.None);
        var r4 = await getQueue.Handle(new GetOwnerRejoinRequestsQuery(_workerTask.Id), CancellationToken.None);
        var r5 = await approve.Handle(new ApproveWorkerRejoinRequestCommand(_workerTask.Id, Guid.NewGuid(), _requestRowVersionBase64, _initialRowVersionBase64, Guid.NewGuid()), CancellationToken.None);
        var r6 = await deny.Handle(new DenyWorkerRejoinRequestCommand(_workerTask.Id, Guid.NewGuid(), _requestRowVersionBase64, _initialRowVersionBase64), CancellationToken.None);
        var r7 = await reserve.Handle(new ReserveWorkerRejoinAdmissionCommand(_workerTask.Id, "rcpt-1", _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure && r1.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r2.IsFailure && r2.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r3.IsFailure && r3.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r4.IsFailure && r4.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r5.IsFailure && r5.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r6.IsFailure && r6.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(r7.IsFailure && r7.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
        });
    }

    #endregion

    #region UT-WPT-040: Owner Rejoin Requests Queue Filtering, Ordering & Pagination (O4)

    [Test]
    public void UT_WPT_040_GetOwnerRejoinRequestsQueryValidator_EnforcesBoundsAnd10000OffsetWindowCeiling()
    {
        var validator = new GetOwnerRejoinRequestsQueryValidator();

        var validBoundary = validator.TestValidate(new GetOwnerRejoinRequestsQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 20));
        var exceeded = validator.TestValidate(new GetOwnerRejoinRequestsQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 21));
        var hugeOverflow = validator.TestValidate(new GetOwnerRejoinRequestsQuery(Guid.NewGuid(), PageNumber: 1_000_000_000, PageSize: 20));
        var zeroPage = validator.TestValidate(new GetOwnerRejoinRequestsQuery(Guid.NewGuid(), PageNumber: 0, PageSize: 20));
        var oversizedPage = validator.TestValidate(new GetOwnerRejoinRequestsQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 101));

        Assert.Multiple(() =>
        {
            validBoundary.ShouldNotHaveAnyValidationErrors();
            exceeded.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
            hugeOverflow.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
            zeroPage.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
            oversizedPage.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        });
    }

    [Test]
    public async Task UT_WPT_040_GetOwnerRejoinRequests_EvaluatesActivePredicateAgainstUnfilteredRequestsAndOrdersDeterministically()
    {
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_workerTask.Id, 1, "epoch-1", _now));
        var idLowTie = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var idHighTie = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var idLatest = Guid.Parse("33333333-3333-3333-3333-333333333333");

        // Unexpired active items
        var reqLatestApproved = CreateRequest(idLatest, 1, "epoch-1", WorkerSeatClass.OwnerReserved, "Le C", "0903", _now.AddMinutes(-1), _now.AddMinutes(14));
        reqLatestApproved.Approve(Guid.NewGuid(), _ownerAlphaId, _now);

        var reqTieB = CreateRequest(idHighTie, 1, "epoch-1", WorkerSeatClass.Public, "Tran B", "0902", _now.AddMinutes(-5), _now.AddMinutes(10));
        var reqTieA = CreateRequest(idLowTie, 1, "epoch-1", WorkerSeatClass.Public, "Nguyen A", "0901", _now.AddMinutes(-5), _now.AddMinutes(10));

        // Excluded items (must be filtered out by specification/queries without fake pre-filtering)
        var denied = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Denied", "0991", _now.AddMinutes(-2), _now.AddMinutes(13));
        denied.Deny(_ownerAlphaId, _now);

        var redeemed = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Redeemed", "0992", _now.AddMinutes(-2), _now.AddMinutes(13));
        redeemed.Approve(Guid.NewGuid(), _ownerAlphaId, _now);
        redeemed.Redeem(Guid.NewGuid(), _now);

        var explicitExpired = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Expired State", "0993", _now.AddMinutes(-2), _now.AddMinutes(13));
        explicitExpired.MarkExpired(_now);

        var timeExpiredPending = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Time Expired", "0994", _now.AddMinutes(-15), _now);

        var invalidated = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Invalidated", "0995", _now.AddMinutes(-2), _now.AddMinutes(13));
        invalidated.InvalidateAndRedactForRestore(_now);

        _securityRepo.RejoinRequests.AddRange([reqTieB, reqLatestApproved, reqTieA, denied, redeemed, explicitExpired, timeExpiredPending, invalidated]);

        var queries = new FakeWorkerPortalQueries(_securityRepo, _careTaskRepo);
        var handler = new GetOwnerRejoinRequestsQueryHandler(_careTaskRepo, new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, queries, _currentUser, _timeProvider);

        var result = await handler.Handle(new GetOwnerRejoinRequestsQuery(_workerTask.Id, PageNumber: 1, PageSize: 20), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var page = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(page.Items, Has.Count.EqualTo(3));

            // Sort order: CreatedAt DESC, then RequestId ASC
            Assert.That(page.Items[0].RequestId, Is.EqualTo(idLatest));
            Assert.That(page.Items[0].Status, Is.EqualTo("Approved"));
            Assert.That(page.Items[0].SeatClass, Is.EqualTo("OwnerReserved"));
            Assert.That(page.Items[0].TaskRowVersion, Is.EqualTo(_initialRowVersionBase64));

            Assert.That(page.Items[1].RequestId, Is.EqualTo(idLowTie));
            Assert.That(page.Items[1].Status, Is.EqualTo("Pending"));
            Assert.That(page.Items[1].SeatClass, Is.EqualTo("Public"));

            Assert.That(page.Items[2].RequestId, Is.EqualTo(idHighTie));

            // Ensure specification predicate directly excludes terminal/expired/invalidated
            Assert.That(WorkerRejoinQueueSpecification.IsActiveQueueEntry(timeExpiredPending, 1, "epoch-1", _now), Is.False);
            Assert.That(WorkerRejoinQueueSpecification.IsActiveQueueEntry(denied, 1, "epoch-1", _now), Is.False);
            Assert.That(WorkerRejoinQueueSpecification.IsActiveQueueEntry(redeemed, 1, "epoch-1", _now), Is.False);
            Assert.That(WorkerRejoinQueueSpecification.IsActiveQueueEntry(explicitExpired, 1, "epoch-1", _now), Is.False);
            Assert.That(WorkerRejoinQueueSpecification.IsActiveQueueEntry(invalidated, 1, "epoch-1", _now), Is.False);
        });
    }

    #endregion

    #region O5, O6, O7: Approve, Deny, and Reserve Rejoin Admission

    [Test]
    public void O5_O6_O7_Validators_EnforceRequiredFieldsAnd8ByteRowVersions()
    {
        var approveValidator = new ApproveWorkerRejoinRequestCommandValidator();
        var denyValidator = new DenyWorkerRejoinRequestCommandValidator();
        var reserveValidator = new ReserveWorkerRejoinAdmissionCommandValidator();

        var badApprove = approveValidator.TestValidate(new ApproveWorkerRejoinRequestCommand(
            Guid.Empty, Guid.Empty, "bad", string.Empty, Guid.Empty));
        var badDeny = denyValidator.TestValidate(new DenyWorkerRejoinRequestCommand(
            Guid.Empty, Guid.Empty, string.Empty, "bad"));
        var badReserveEmpty = reserveValidator.TestValidate(new ReserveWorkerRejoinAdmissionCommand(
            Guid.Empty, "   ", "bad"));
        var badReserveLong = reserveValidator.TestValidate(new ReserveWorkerRejoinAdmissionCommand(
            Guid.NewGuid(), new string('r', 129), _initialRowVersionBase64));

        Assert.Multiple(() =>
        {
            badApprove.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(CareTaskValidationCodes.IdRequired);
            badApprove.ShouldHaveValidationErrorFor(x => x.RequestId).WithErrorCode(WorkerPortalValidationCodes.RequestIdRequired);
            badApprove.ShouldHaveValidationErrorFor(x => x.RequestRowVersion).WithErrorCode(WorkerPortalValidationCodes.RequestRowVersionInvalidFormat);
            badApprove.ShouldHaveValidationErrorFor(x => x.TaskRowVersion).WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionRequired);
            badApprove.ShouldHaveValidationErrorFor(x => x.SelectedWorkerId).WithErrorCode(WorkerPortalValidationCodes.SelectedWorkerIdRequired);

            badDeny.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(CareTaskValidationCodes.IdRequired);
            badDeny.ShouldHaveValidationErrorFor(x => x.RequestId).WithErrorCode(WorkerPortalValidationCodes.RequestIdRequired);
            badDeny.ShouldHaveValidationErrorFor(x => x.RequestRowVersion).WithErrorCode(WorkerPortalValidationCodes.RequestRowVersionRequired);
            badDeny.ShouldHaveValidationErrorFor(x => x.TaskRowVersion).WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionInvalidFormat);

            badReserveEmpty.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(CareTaskValidationCodes.IdRequired);
            badReserveEmpty.ShouldHaveValidationErrorFor(x => x.AdmissionReceiptId).WithErrorCode(WorkerPortalValidationCodes.AdmissionReceiptIdRequired);
            badReserveEmpty.ShouldHaveValidationErrorFor(x => x.TaskRowVersion).WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionInvalidFormat);
            badReserveLong.ShouldHaveValidationErrorFor(x => x.AdmissionReceiptId).WithErrorCode(WorkerPortalValidationCodes.AdmissionReceiptIdTooLong);
        });
    }

    [Test]
    public async Task O5_ApproveWorkerRejoinRequest_ValidatesWorkerOrchardExpiryAndApprovesWithoutExtendingTtlOrIssuingJwt()
    {
        _workerTask.ActivateInvitation("hash-1", "prot-1");
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_workerTask.Id, 1, "epoch-1", _now));

        var orchardWorker = Worker.Create(_orchardAlpha.Id, "Nguyen Van A", "0901234567", _now).Value;
        var foreignWorker = Worker.Create(_orchardBeta.Id, "Foreign Worker", "0909998888", _now).Value;
        _workerRepo.Workers.Add(orchardWorker);
        _workerRepo.Workers.Add(foreignWorker);

        var originalExpiry = _now.AddMinutes(15);
        var pendingReq = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Nguyen A", "0901234567", _now, originalExpiry);
        FakeWorkerSecurityRepository.SetRowVersion(pendingReq, _requestRowVersion);
        _securityRepo.RejoinRequests.Add(pendingReq);

        var handler = new ApproveWorkerRejoinRequestCommandHandler(
            _careTaskRepo, _orchardRepo, _workerRepo, _securityRepo, _historyRepo, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // Foreign worker -> 404 Worker.NotFound
        var foreignRes = await handler.Handle(new ApproveWorkerRejoinRequestCommand(
            _workerTask.Id, pendingReq.Id, _requestRowVersionBase64, _initialRowVersionBase64, foreignWorker.Id), CancellationToken.None);
        Assert.That(foreignRes.IsFailure && foreignRes.Error.Code == WorkerErrors.NotFoundCode, Is.True);

        // Valid orchard worker -> Approved, SeatClass/ExpiresAt/PII unchanged, no JWT issued, audit recorded
        var approveRes = await handler.Handle(new ApproveWorkerRejoinRequestCommand(
            _workerTask.Id, pendingReq.Id, _requestRowVersionBase64, _initialRowVersionBase64, orchardWorker.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(approveRes.IsSuccess, Is.True);
            Assert.That(approveRes.Value.RequestId, Is.EqualTo(pendingReq.Id));
            Assert.That(approveRes.Value.Status, Is.EqualTo("Approved"));
            Assert.That(pendingReq.State, Is.EqualTo(WorkerRejoinRequestState.Approved));
            Assert.That(pendingReq.SeatClass, Is.EqualTo(WorkerSeatClass.Public));
            Assert.That(pendingReq.ExpiresAt, Is.EqualTo(originalExpiry));
            Assert.That(pendingReq.SelectedWorkerId, Is.EqualTo(orchardWorker.Id));
            Assert.That(pendingReq.RequestedName, Is.EqualTo("Nguyen A"));
            Assert.That(pendingReq.RequestedPhone, Is.EqualTo("0901234567"));
            Assert.That(_historyRepo.Histories.Any(h => h.ActorType == ActorType.User && h.ChangedBy == _ownerAlphaId), Is.True);
        });

        // Second approve on already Approved request -> 409 WorkerPortal.RequestNotPending
        var secondApprove = await handler.Handle(new ApproveWorkerRejoinRequestCommand(
            _workerTask.Id, pendingReq.Id, _requestRowVersionBase64, _initialRowVersionBase64, orchardWorker.Id), CancellationToken.None);
        Assert.That(secondApprove.IsFailure && secondApprove.Error.Code == WorkerPortalErrors.RequestNotPending.Code, Is.True);

        // Expired Pending request -> 409 WorkerPortal.RequestExpired
        var expiredReq = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Expired", "0900000001", _now.AddMinutes(-20), _now.AddMinutes(-5));
        FakeWorkerSecurityRepository.SetRowVersion(expiredReq, _requestRowVersion);
        _securityRepo.RejoinRequests.Add(expiredReq);

        var expiredRes = await handler.Handle(new ApproveWorkerRejoinRequestCommand(
            _workerTask.Id, expiredReq.Id, _requestRowVersionBase64, _initialRowVersionBase64, orchardWorker.Id), CancellationToken.None);
        Assert.That(expiredRes.IsFailure && expiredRes.Error.Code == WorkerPortalErrors.RequestExpired.Code, Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DecideRejoin_WhenOwnershipChangesBeforeLock_ReturnsNotFoundWithoutMutation(bool approve)
    {
        _workerTask.ActivateInvitation("hash", "protected");
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_workerTask.Id, 1, "epoch-1", _now));
        var pending = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Worker", "0901234567",
            _now, _now.AddMinutes(15));
        FakeWorkerSecurityRepository.SetRowVersion(pending, _requestRowVersion);
        _securityRepo.RejoinRequests.Add(pending);
        _coordinator.BeforeAction = () => _orchardRepo.Orchards.Clear();

        var result = approve
            ? await new ApproveWorkerRejoinRequestCommandHandler(
                _careTaskRepo, _orchardRepo, _workerRepo, _securityRepo, _historyRepo, _coordinator,
                _currentUser, _timeProvider, _clientIpProvider)
                .Handle(new(_workerTask.Id, pending.Id, _requestRowVersionBase64, _initialRowVersionBase64, Guid.NewGuid()),
                    CancellationToken.None)
            : await new DenyWorkerRejoinRequestCommandHandler(
                _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
                _currentUser, _timeProvider, _clientIpProvider)
                .Handle(new(_workerTask.Id, pending.Id, _requestRowVersionBase64, _initialRowVersionBase64),
                    CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFound(_workerTask.Id).Code));
            Assert.That(_orchardRepo.Orchards, Is.Empty);
            Assert.That(pending.State, Is.EqualTo(WorkerRejoinRequestState.Pending));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task O6_DenyWorkerRejoinRequest_TransitionsToDeniedAndSchedules7DayPiiRedaction()
    {
        _workerTask.ActivateInvitation("hash-1", "prot-1");
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_workerTask.Id, 1, "epoch-1", _now));

        var pendingReq = CreateRequest(Guid.NewGuid(), 1, "epoch-1", WorkerSeatClass.Public, "Tran B", "0912345678", _now, _now.AddMinutes(15));
        FakeWorkerSecurityRepository.SetRowVersion(pendingReq, _requestRowVersion);
        _securityRepo.RejoinRequests.Add(pendingReq);

        var handler = new DenyWorkerRejoinRequestCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        var denyRes = await handler.Handle(new DenyWorkerRejoinRequestCommand(
            _workerTask.Id, pendingReq.Id, _requestRowVersionBase64, _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(denyRes.IsSuccess, Is.True);
            Assert.That(denyRes.Value.Status, Is.EqualTo("Denied"));
            Assert.That(pendingReq.State, Is.EqualTo(WorkerRejoinRequestState.Denied));
            Assert.That(pendingReq.EffectiveTerminalAt, Is.EqualTo(_now));
            Assert.That(pendingReq.PiiDeleteDueAt, Is.EqualTo(_now.AddDays(7)));
            Assert.That(_historyRepo.Histories.Any(h => h.ActorType == ActorType.User && h.ChangedBy == _ownerAlphaId), Is.True);
        });

        // Unknown requestId -> 404 WorkerPortal.RequestNotFound
        var missingRes = await handler.Handle(new DenyWorkerRejoinRequestCommand(
            _workerTask.Id, Guid.NewGuid(), _requestRowVersionBase64, _initialRowVersionBase64), CancellationToken.None);
        Assert.That(missingRes.IsFailure && missingRes.Error.Code == WorkerPortalErrors.RequestNotFound.Code, Is.True);
    }

    [Test]
    public async Task O7_ReserveWorkerRejoinAdmission_ReservesSeatIdempotentlyAndEnforcesConflicts()
    {
        _workerTask.ActivateInvitation("hash-1", "prot-1");
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_workerTask.Id, 1, "epoch-1", _now));

        var bootstrapExpires = _now.AddMinutes(5);
        var session1 = WorkerPortalSession.CreateWorkerJoin(
            Guid.NewGuid(), _workerTask.Id, 1, "epoch-1", "rcpt-1", "join-kid-v2", Guid.NewGuid(), _now, bootstrapExpires);
        var session2 = WorkerPortalSession.CreateWorkerJoin(
            Guid.NewGuid(), _workerTask.Id, 1, "epoch-1", "rcpt-2", "join-kid-v2", Guid.NewGuid(), _now, bootstrapExpires);
        _securityRepo.Sessions.AddRange([session1, session2]);

        var handler = new ReserveWorkerRejoinAdmissionCommandHandler(
            _careTaskRepo, _orchardRepo, _securityRepo, _historyRepo, _coordinator,
            _currentUser, _timeProvider, _clientIpProvider);

        // Unknown receipt -> 409 WorkerPortal.AdmissionReceiptUnavailable
        var missingReceipt = await handler.Handle(
            new ReserveWorkerRejoinAdmissionCommand(_workerTask.Id, "missing-rcpt", _initialRowVersionBase64), CancellationToken.None);
        Assert.That(missingReceipt.IsFailure && missingReceipt.Error.Code == WorkerPortalErrors.AdmissionReceiptUnavailable.Code, Is.True);

        // Reserve rcpt-1 -> Reserved with ExpiresAt <= bootstrapExpires
        var reserve1 = await handler.Handle(
            new ReserveWorkerRejoinAdmissionCommand(_workerTask.Id, "rcpt-1", _initialRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(reserve1.IsSuccess, Is.True);
            Assert.That(reserve1.Value.TaskId, Is.EqualTo(_workerTask.Id));
            Assert.That(reserve1.Value.AdmissionReceiptId, Is.EqualTo("rcpt-1"));
            Assert.That(reserve1.Value.Status, Is.EqualTo("Reserved"));
            Assert.That(reserve1.Value.ExpiresAt, Is.LessThanOrEqualTo(bootstrapExpires));
            Assert.That(_securityRepo.Reservations, Has.Count.EqualTo(1));
        });

        // Replay rcpt-1 with matching taskRowVersion -> returns identical reservation
        var replay = await handler.Handle(
            new ReserveWorkerRejoinAdmissionCommand(_workerTask.Id, "rcpt-1", _initialRowVersionBase64), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(replay.IsSuccess, Is.True);
            Assert.That(replay.Value.ReservationId, Is.EqualTo(reserve1.Value.ReservationId));
            Assert.That(_securityRepo.Reservations, Has.Count.EqualTo(1));
        });

        // Reserve rcpt-2 while rcpt-1 holds the 1 Owner-reserved seat -> 409 WorkerPortal.AdmissionSeatBusy
        var busy = await handler.Handle(
            new ReserveWorkerRejoinAdmissionCommand(_workerTask.Id, "rcpt-2", _initialRowVersionBase64), CancellationToken.None);
        Assert.That(busy.IsFailure && busy.Error.Code == WorkerPortalErrors.AdmissionSeatBusy.Code, Is.True);
    }

    #endregion

    private static WorkerRejoinRequest CreateRequest(
        Guid id,
        Guid taskId,
        int generation,
        string restoreEpoch,
        WorkerSeatClass seatClass,
        string name,
        string phone,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) =>
        WorkerRejoinRequest.Create(
            id,
            taskId,
            generation,
            restoreEpoch,
            Guid.NewGuid(),
            seatClass,
            reservationId: null,
            requestedName: name,
            requestedPhone: phone,
            issuedRecoveryKid: "recovery-kid-v2",
            recoveryJti: Guid.NewGuid(),
            createdAt: createdAt,
            expiresAt: expiresAt);

    private WorkerRejoinRequest CreateRequest(
        Guid id,
        int generation,
        string restoreEpoch,
        WorkerSeatClass seatClass,
        string name,
        string phone,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) =>
        CreateRequest(id, _workerTask.Id, generation, restoreEpoch, seatClass, name, phone, createdAt, expiresAt);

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
        {
            var prefix = $"prot:{taskId:N}:{generation}:";
            return protectedToken.StartsWith(prefix, StringComparison.Ordinal)
                ? protectedToken[prefix.Length..]
                : null;
        }

        public string BuildInvitationUrl(string rawToken)
            => $"https://portal.hqscare.local/worker/join?token={rawToken}";
    }

    private sealed class FakeWorkerSecurityRepository(DateTimeOffset utcNow) : IWorkerSecurityRepository
    {
        public WorkerSecurityRoot SecurityRoot { get; } = WorkerSecurityRoot.Create("dep-test", "epoch-1", utcNow);
        public List<WorkerTaskSecurityState> TaskStates { get; } = [];
        public List<WorkerPortalSession> Sessions { get; } = [];
        public List<WorkerRejoinAdmissionReservation> Reservations { get; } = [];
        public List<WorkerRejoinRequest> RejoinRequests { get; } = [];
        public List<(Guid TaskId, int Generation)> InvalidatedTaskGenerations { get; } = [];

        public static void SetRowVersion(WorkerRejoinRequest request, byte[] rowVersion)
            => typeof(WorkerRejoinRequest).GetProperty(nameof(WorkerRejoinRequest.RowVersion))!.SetValue(request, rowVersion);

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
            => Task.FromResult<CareTask?>(null);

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
        {
            InvalidatedTaskGenerations.Add((taskId, generation));
            foreach (var session in Sessions.Where(s => s.CareTaskId == taskId && s.InvitationGeneration == generation))
            {
                session.Revoke(nowUtc, reason);
            }

            foreach (var request in RejoinRequests.Where(r => r.CareTaskId == taskId && r.InvitationGeneration == generation))
            {
                request.Invalidate(nowUtc);
            }

            foreach (var reservation in Reservations.Where(r => r.CareTaskId == taskId && r.InvitationGeneration == generation))
            {
                reservation.Invalidate();
            }

            return Task.CompletedTask;
        }

        public Task RevokeWorkerTaskSessionsForWorkerAsync(Guid taskId, Guid workerId, DateTimeOffset nowUtc, string reason, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task InvalidateCompetingApprovedGrantsAsync(Guid taskId, int generation, Guid workerId, Guid redeemedRequestId, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeWorkerPortalQueries(
        FakeWorkerSecurityRepository securityRepo,
        FakeCareTaskRepository? careTaskRepo = null) : IWorkerPortalQueries
    {
        public Task<PaginatedList<WorkerRejoinRequestItemResponse>> GetOwnerRejoinRequestsAsync(
            Guid taskId,
            Guid ownerId,
            int pageNumber,
            int pageSize,
            DateTimeOffset utcNow,
            CancellationToken ct = default)
        {
            var task = careTaskRepo?.Tasks.FirstOrDefault(t => t.Id == taskId);
            var taskRowVersion = RowVersionHelper.ToBase64(task?.RowVersion);
            var state = securityRepo.TaskStates.FirstOrDefault(s => s.CareTaskId == taskId);
            var generation = state?.InvitationGeneration ?? 0;
            var epoch = state?.RestoreEpoch ?? securityRepo.SecurityRoot.RestoreEpoch;

            var filtered = WorkerRejoinQueueSpecification.FilterAndOrder(
                securityRepo.RejoinRequests.Where(r => r.CareTaskId == taskId),
                generation,
                epoch,
                utcNow)
                .ToList();

            var paged = filtered
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select(r => new WorkerRejoinRequestItemResponse(
                    r.Id,
                    r.RequestedName ?? string.Empty,
                    r.RequestedPhone ?? string.Empty,
                    r.State.ToString(),
                    r.SeatClass.ToString(),
                    r.CreatedAt,
                    r.ExpiresAt,
                    RowVersionHelper.ToBase64(r.RowVersion),
                    taskRowVersion))
                .ToList();

            return Task.FromResult(new PaginatedList<WorkerRejoinRequestItemResponse>(paged, filtered.Count, pageNumber, pageSize));
        }
    }

    private sealed class FakeWorkerPortalCoordinator : IWorkerPortalCoordinator
    {
        public Action? BeforeAction { get; set; }

        public async Task<Result<T>> ExecuteAsync<T>(
            IReadOnlyList<WorkerPortalLockRequest> locks,
            Func<CancellationToken, Task<Result<T>>> action,
            CancellationToken ct = default)
        {
            BeforeAction?.Invoke();
            return await action(ct);
        }
    }
}
