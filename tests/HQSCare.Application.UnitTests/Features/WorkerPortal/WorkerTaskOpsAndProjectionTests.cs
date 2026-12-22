using System.Text;
using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionTextChunks;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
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
/// Unit tests for Worker Portal operational read/progress endpoints (W6-W10),
/// Int64 completion history and subresource endpoints (W14-W19, &lt;= 2^53 - 1),
/// Rune text chunking, raw JSON backfill validation, and candidate lifecycle policy.
/// Covers UT-WPT-016..025, UT-WPT-035..044, UT-WPT-048, and UT-WPT-050..053 per SPEC §3, §4, §5.2-5.4, §6.4.
/// </summary>
[TestFixture]
public sealed class WorkerTaskOpsAndProjectionTests
{
    private const long _maxSafeInt = 9_007_199_254_740_991L;

    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 14, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _initialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string _initialRowVersionBase64 = RowVersionHelper.ToBase64(_initialRowVersion);
    private static readonly byte[] _staleRowVersion = [9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly string _staleRowVersionBase64 = RowVersionHelper.ToBase64(_staleRowVersion);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeWorkerSecurityRepository _securityRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeWorkerPortalTaskQueries _taskQueries = null!;
    private FakeWorkerCompletionProjectionQueries _projectionQueries = null!;
    private FakeWorkerPortalCoordinator _coordinator = null!;
    private FakeWorkerCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    private Guid _ownerAlphaId;
    private Guid _orchardId;
    private Guid _workerId;
    private Guid _workerSid;
    private Zone _zoneAlpha = null!;
    private CareTask _taskA = null!;
    private Worker _worker = null!;

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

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
            targetZone: zone,
            workInstructions: "Weed Row 1",
            notes: "Special organic area").Value;
    }

    [SetUp]
    public void SetUp()
    {
        _ownerAlphaId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _workerId = Guid.NewGuid();
        _workerSid = Guid.NewGuid();
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("203.0.113.15");

        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _securityRepo = new FakeWorkerSecurityRepository(_now);
        _historyRepo = new FakeChangeHistoryRepository();
        _taskQueries = new FakeWorkerPortalTaskQueries();
        _projectionQueries = new FakeWorkerCompletionProjectionQueries();
        _coordinator = new FakeWorkerPortalCoordinator();

        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre", ownerId: _ownerAlphaId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.Id))!.SetValue(orchard, _orchardId);
        _orchardRepo.Orchards.Add(orchard);

        _zoneAlpha = Zone.Create(_orchardId, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _taskA = CreateTask(_orchardId, _zoneAlpha, CareTaskExecutionMethod.Worker);
        _taskA.ActivateInvitation("hash-1", "prot-1");
        FakeCareTaskRepository.SetRowVersion(_taskA, _initialRowVersion);
        _careTaskRepo.Tasks.Add(_taskA);

        _worker = Worker.Create(_orchardId, "Nguyen Van B", "0901234567", _now).Value;
        typeof(Worker).GetProperty(nameof(Worker.Id))!.SetValue(_worker, _workerId);
        _taskA.JoinWorker(_worker, _now);

        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(_taskA.Id, 1, "epoch-1", _now));
        _securityRepo.Sessions.Add(WorkerPortalSession.CreateWorkerTask(
            _workerSid,
            _taskA.Id,
            _workerId,
            _taskA.AssignedWorkers.Single().Id,
            1,
            "epoch-1",
            "task-kid-v2",
            Guid.NewGuid(),
            _now,
            _now.AddHours(8)));

        _currentUser = new FakeWorkerCurrentUser(ActorContext.WorkerTask(_workerId, _workerSid, _taskA.Id, 1));
    }

    #region UT-WPT-016..019: Worker Task Detail & Authorization Boundary (W6)

    [Test]
    public async Task UT_WPT_016_UT_WPT_017_UT_WPT_018_GetWorkerTaskDetail_ProjectsScalarAllowlistBoundedTargetAndOmitsFinancialFields()
    {
        var rowId = Guid.NewGuid();
        var target = new WorkerTaskTargetResponse("Row", _zoneAlpha.Id, "Zone 1", rowId, "Row 2", null, null);
        var expectedDetail = new WorkerTaskDetailResponse(
            Id: _taskA.Id,
            TaskType: "RoutineCare",
            Status: "InProgress",
            ExecutionDate: _today.AddDays(1),
            StartedAt: _now,
            WorkInstructions: "Weed Row 1",
            Notes: "Special organic area",
            ReworkReason: null,
            RowVersion: _initialRowVersionBase64,
            Target: target);

        _taskQueries.TaskDetailResult = Result.Success(expectedDetail);

        var handler = new GetWorkerTaskDetailQueryHandler(_taskQueries, _currentUser);
        var result = await handler.Handle(new GetWorkerTaskDetailQuery(_taskA.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;
        var json = JsonSerializer.Serialize(dto, CamelCaseJsonOptions);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var propertyNames = root.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(_taskA.Id));
            Assert.That(dto.TaskType, Is.EqualTo("RoutineCare"));
            Assert.That(dto.Status, Is.EqualTo("InProgress"));
            Assert.That(dto.WorkInstructions, Is.EqualTo("Weed Row 1"));
            Assert.That(dto.Notes, Is.EqualTo("Special organic area"));
            Assert.That(dto.RowVersion, Is.EqualTo(_initialRowVersionBase64));
            Assert.That(dto.Target.Scope, Is.EqualTo("Row"));
            Assert.That(dto.Target.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(dto.Target.TargetRowId, Is.EqualTo(rowId));
            Assert.That(dto.Target.RowName, Is.EqualTo("Row 2"));
            Assert.That(root.GetProperty("target").TryGetProperty("rowCode", out _), Is.False);

            string[] allowlist =
            [
                "id", "taskType", "status", "executionDate", "startedAt",
                "workInstructions", "notes", "reworkReason", "rowVersion", "target"
            ];
            Assert.That(propertyNames, Is.EquivalentTo(allowlist));

            string[] forbiddenFields =
            [
                "totalLaborCost", "laborCostNote", "plannedLaborCost", "actualLaborCost",
                "hourlyRate", "totalCost", "materialValuation", "ownerSecretNotes", "ownerId", "assignedWorkers"
            ];
            foreach (var forbidden in forbiddenFields)
            {
                Assert.That(propertyNames.Contains(forbidden), Is.False, $"Worker detail JSON must omit '{forbidden}'.");
            }
        });
    }

    [Test]
    public async Task UT_WPT_019_WorkerTaskQueriesAndProgress_EnforceTaskBoundaryAndPurposeSegregation()
    {
        var foreignTaskId = Guid.NewGuid();

        var detailHandler = new GetWorkerTaskDetailQueryHandler(_taskQueries, _currentUser);
        var progressQueryHandler = new GetWorkerProgressUpdatesQueryHandler(_taskQueries, _currentUser);
        var resourcesHandler = new GetWorkerResourcesQueryHandler(_taskQueries, _currentUser);
        var plantsHandler = new GetWorkerTargetPlantsQueryHandler(_taskQueries, _currentUser);
        var historyHandler = new GetWorkerCompletionHistoryQueryHandler(_projectionQueries, _currentUser);
        var currentHandler = new GetWorkerCurrentCompletionQueryHandler(_projectionQueries, _currentUser);
        var progressCmdHandler = new CreateWorkerProgressUpdateCommandHandler(
            _careTaskRepo, _securityRepo, _historyRepo, _coordinator, _currentUser, _timeProvider, _clientIpProvider);

        // Route taskId != token claim taskId -> 404 CareTask.NotFound
        var r1 = await detailHandler.Handle(new GetWorkerTaskDetailQuery(foreignTaskId), CancellationToken.None);
        var r2 = await progressQueryHandler.Handle(new GetWorkerProgressUpdatesQuery(foreignTaskId), CancellationToken.None);
        var r3 = await resourcesHandler.Handle(new GetWorkerResourcesQuery(foreignTaskId), CancellationToken.None);
        var r4 = await plantsHandler.Handle(new GetWorkerTargetPlantsQuery(foreignTaskId), CancellationToken.None);
        var r5 = await historyHandler.Handle(new GetWorkerCompletionHistoryQuery(foreignTaskId), CancellationToken.None);
        var r6 = await currentHandler.Handle(new GetWorkerCurrentCompletionQuery(foreignTaskId), CancellationToken.None);
        var r7 = await progressCmdHandler.Handle(
            new CreateWorkerProgressUpdateCommand(foreignTaskId, "Progress note", "None", _initialRowVersionBase64),
            CancellationToken.None);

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

        // Wrong purpose (WorkerJoin / WorkerRecovery) -> 401 WorkerPortal.CredentialRejected
        _currentUser.SetContext(ActorContext.WorkerJoin(Guid.NewGuid(), _taskA.Id, 1));
        var wrongPurposeDetail = await detailHandler.Handle(new GetWorkerTaskDetailQuery(_taskA.Id), CancellationToken.None);
        var wrongPurposeHistory = await historyHandler.Handle(new GetWorkerCompletionHistoryQuery(_taskA.Id), CancellationToken.None);
        var wrongPurposeProgress = await progressCmdHandler.Handle(
            new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", _initialRowVersionBase64),
            CancellationToken.None);

        _currentUser.SetContext(ActorContext.WorkerRecovery(Guid.NewGuid(), Guid.NewGuid(), _taskA.Id, 1));
        var recoveryProgress = await progressCmdHandler.Handle(
            new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(wrongPurposeDetail.IsFailure && wrongPurposeDetail.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(wrongPurposeHistory.IsFailure && wrongPurposeHistory.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(wrongPurposeProgress.IsFailure && wrongPurposeProgress.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(recoveryProgress.IsFailure && recoveryProgress.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
        });
    }

    #endregion

    #region UT-WPT-020..025 & UT-WPT-048: Create Progress Update (W8)

    [Test]
    public void UT_WPT_020_UT_WPT_021_UT_WPT_022_CreateWorkerProgressUpdateCommandValidator_EnforcesNoteIssueFlagAndRowVersion()
    {
        var validator = new CreateWorkerProgressUpdateCommandValidator();

        var validLower = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "N", "None", _initialRowVersionBase64));
        var validUpper = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, new string('N', 1000), "MaterialShortage", _initialRowVersionBase64));
        var validTool = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "  Trimmed note  ", "ToolIssue", _initialRowVersionBase64));

        var emptyTaskId = validator.TestValidate(new CreateWorkerProgressUpdateCommand(Guid.Empty, "Note", "None", _initialRowVersionBase64));
        var emptyNote = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, string.Empty, "None", _initialRowVersionBase64));
        var whitespaceNote = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "   ", "None", _initialRowVersionBase64));
        var tooLongNote = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, new string('N', 1001), "None", _initialRowVersionBase64));

        var nullFlag = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", null, _initialRowVersionBase64));
        var emptyFlag = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", string.Empty, _initialRowVersionBase64));
        var invalidFlag = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "InvalidIssue", _initialRowVersionBase64));
        var numericFlag = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "0", _initialRowVersionBase64));

        var nullRv = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", null));
        var emptyRv = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", string.Empty));
        var invalidBase64Rv = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", "not-base64"));
        var fiveByteRv = validator.TestValidate(new CreateWorkerProgressUpdateCommand(_taskA.Id, "Note", "None", "AQIDBAU="));

        Assert.Multiple(() =>
        {
            validLower.ShouldNotHaveAnyValidationErrors();
            validUpper.ShouldNotHaveAnyValidationErrors();
            validTool.ShouldNotHaveAnyValidationErrors();

            emptyTaskId.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
            emptyNote.ShouldHaveValidationErrorFor(x => x.Note).WithErrorCode(WorkerPortalValidationCodes.NoteRequired);
            whitespaceNote.ShouldHaveValidationErrorFor(x => x.Note).WithErrorCode(WorkerPortalValidationCodes.NoteRequired);
            tooLongNote.ShouldHaveValidationErrorFor(x => x.Note).WithErrorCode(WorkerPortalValidationCodes.NoteMaxLength);

            nullFlag.ShouldHaveValidationErrorFor(x => x.IssueFlag).WithErrorCode(WorkerPortalValidationCodes.IssueFlagRequired);
            emptyFlag.ShouldHaveValidationErrorFor(x => x.IssueFlag).WithErrorCode(WorkerPortalValidationCodes.IssueFlagRequired);
            invalidFlag.ShouldHaveValidationErrorFor(x => x.IssueFlag).WithErrorCode(WorkerPortalValidationCodes.IssueFlagInvalid);
            numericFlag.ShouldHaveValidationErrorFor(x => x.IssueFlag).WithErrorCode(WorkerPortalValidationCodes.IssueFlagInvalid);

            nullRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            emptyRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            invalidBase64Rv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
            fiveByteRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
        });
    }

    [Test]
    public async Task UT_WPT_023_UT_WPT_024_UT_WPT_025_UT_WPT_048_CreateWorkerProgressUpdate_TransitionsScheduledToInProgress_PreservesInvariantAndRejectsTerminalOrStale()
    {
        var handler = new CreateWorkerProgressUpdateCommandHandler(
            _careTaskRepo, _securityRepo, _historyRepo, _coordinator, _currentUser, _timeProvider, _clientIpProvider);

        // Stale rowVersion -> 409 Common.ConcurrencyConflict without mutating task or audit
        var staleResult = await handler.Handle(
            new CreateWorkerProgressUpdateCommand(_taskA.Id, "Stale attempt", "None", _staleRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_taskA.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(_taskA.ProgressUpdates, Is.Empty);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });

        // First progress on Scheduled -> transitions to InProgress, keeps IsInvitationActive, records WorkerToken provenance
        var firstResult = await handler.Handle(
            new CreateWorkerProgressUpdateCommand(_taskA.Id, "  Weeded first rows  ", "MaterialShortage", _initialRowVersionBase64),
            CancellationToken.None);

        Assert.That(firstResult.IsSuccess, Is.True);
        var dto1 = firstResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(dto1.TaskId, Is.EqualTo(_taskA.Id));
            Assert.That(dto1.Note, Is.EqualTo("Weeded first rows"));
            Assert.That(dto1.IssueFlag, Is.EqualTo("MaterialShortage"));
            Assert.That(dto1.UpdatedAt, Is.EqualTo(_now));
            Assert.That(_taskA.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_taskA.StartedAt, Is.EqualTo(_now));
            Assert.That(_taskA.IsInvitationActive, Is.True);
            Assert.That(_taskA.ProgressUpdates, Has.Count.EqualTo(1));
            Assert.That(_taskA.ProgressUpdates.Single().WorkerId, Is.EqualTo(_workerId));
            Assert.That(_coordinator.LastAcquiredLocks, Has.Count.EqualTo(1));
            Assert.That(_coordinator.LastAcquiredLocks[0], Is.EqualTo(new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, _taskA.Id)));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ActorType, Is.EqualTo(ActorType.WorkerToken));
            Assert.That(_historyRepo.Histories[0].ChangedBy, Is.Null);
            Assert.That(_historyRepo.Histories[0].NewValues, Does.Contain(_workerId.ToString()));
        });

        // Second progress when already InProgress (UT-WPT-048) appends child cleanly through coordinator without direct handler SaveChanges
        _timeProvider.Advance(TimeSpan.FromMinutes(10));
        var secondResult = await handler.Handle(
            new CreateWorkerProgressUpdateCommand(_taskA.Id, "Continued row 2", "ToolIssue", _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(_taskA.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_taskA.ProgressUpdates, Has.Count.EqualTo(2));
        });

        // Terminal task statuses reject progress update with CareTask.InvalidStatusTransition
        var completedTask = CreateTask(_orchardId, _zoneAlpha, CareTaskExecutionMethod.Worker);
        completedTask.Start(_now);
        completedTask.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Done", _workerId);
        FakeCareTaskRepository.SetRowVersion(completedTask, _initialRowVersion);
        _careTaskRepo.Tasks.Add(completedTask);

        var completedSid = Guid.NewGuid();
        _securityRepo.TaskStates.Add(WorkerTaskSecurityState.Create(completedTask.Id, 1, "epoch-1", _now));
        _securityRepo.Sessions.Add(WorkerPortalSession.CreateWorkerTask(
            completedSid, completedTask.Id, _workerId, Guid.NewGuid(), 1, "epoch-1", "task-kid-v2", Guid.NewGuid(), _now, _now.AddHours(8)));
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, completedSid, completedTask.Id, 1));

        var terminalResult = await handler.Handle(
            new CreateWorkerProgressUpdateCommand(completedTask.Id, "Late update", "None", _initialRowVersionBase64),
            CancellationToken.None);
        Assert.That(terminalResult.IsFailure, Is.True);
        Assert.That(terminalResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
    }

    #endregion

    #region UT-WPT-035..044: Pagination, Read Projections & Int64 Ordinal-Range Seeking (W7, W9, W10, W14-W19)

    [Test]
    public void UT_WPT_036_StandardWorkerPagedValidators_UseWorkerPortalCodesAndEnforce10000OffsetWindowCeiling()
    {
        var progressValidator = new GetWorkerProgressUpdatesQueryValidator();
        var resourcesValidator = new GetWorkerResourcesQueryValidator();
        var plantsValidator = new GetWorkerTargetPlantsQueryValidator();

        var validBoundary = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 20));
        var exceededProgress = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 21));
        var hugeOverflow = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.NewGuid(), PageNumber: 1_000_000_000, PageSize: 20));
        var zeroPage = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.NewGuid(), PageNumber: 0, PageSize: 20));
        var oversizedPage = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 101));
        var emptyTask = progressValidator.TestValidate(new GetWorkerProgressUpdatesQuery(Guid.Empty, PageNumber: 1, PageSize: 20));

        var exceededResources = resourcesValidator.TestValidate(new GetWorkerResourcesQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 21));
        var zeroResourcesPage = resourcesValidator.TestValidate(new GetWorkerResourcesQuery(Guid.NewGuid(), PageNumber: 0, PageSize: 20));
        var exceededPlants = plantsValidator.TestValidate(new GetWorkerTargetPlantsQuery(Guid.NewGuid(), PageNumber: 501, PageSize: 21));
        var oversizedPlantsSize = plantsValidator.TestValidate(new GetWorkerTargetPlantsQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 101));

        Assert.Multiple(() =>
        {
            validBoundary.ShouldNotHaveAnyValidationErrors();
            emptyTask.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
            zeroPage.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);
            oversizedPage.ShouldHaveValidationErrorFor(x => x.PageSize).WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);
            exceededProgress.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
            hugeOverflow.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);

            exceededResources.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
            zeroResourcesPage.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);
            exceededPlants.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);
            oversizedPlantsSize.ShouldHaveValidationErrorFor(x => x.PageSize).WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);
        });
    }

    [Test]
    public async Task UT_WPT_037_UT_WPT_038_UT_WPT_039_OperationalListHandlers_ReturnAllowlistedSortedPagesAndMetadata()
    {
        // UT-WPT-037: Progress updates across N=0, N=15, N=55 page 2, out-of-range page 5, ordered UpdatedAt DESC, Id ASC
        var idTieA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var idTieB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var progressHandler = new GetWorkerProgressUpdatesQueryHandler(_taskQueries, _currentUser);

        _taskQueries.ProgressUpdatesResult = Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>([], 0, 1, 20));
        var emptyPage = await progressHandler.Handle(new GetWorkerProgressUpdatesQuery(_taskA.Id, 1, 20), CancellationToken.None);

        WorkerProgressUpdateItemResponse[] page2Items =
        [
            new(idTieA, "Tie A", "None", _now),
            new(idTieB, "Tie B", "ToolIssue", _now)
        ];
        _taskQueries.ProgressUpdatesResult = Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>(page2Items, 55, 2, 20));
        var multiPage = await progressHandler.Handle(new GetWorkerProgressUpdatesQuery(_taskA.Id, 2, 20), CancellationToken.None);

        _taskQueries.ProgressUpdatesResult = Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>([], 55, 5, 20));
        var outOfRange = await progressHandler.Handle(new GetWorkerProgressUpdatesQuery(_taskA.Id, 5, 20), CancellationToken.None);

        // UT-WPT-038: Resources allowlist ordered by inventoryItemId ASC without cost/stock fields
        var itemLow = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var itemHigh = Guid.Parse("20000000-0000-0000-0000-000000000002");
        _taskQueries.ResourcesResult = Result.Success(new PaginatedList<WorkerResourceItemResponse>(
        [
            new WorkerResourceItemResponse(itemLow, "NPK", "kg", 5.5m),
            new WorkerResourceItemResponse(itemHigh, "Pruning Shears", "piece", 2m)
        ], 2, 1, 20));

        var resourcesHandler = new GetWorkerResourcesQueryHandler(_taskQueries, _currentUser);
        var resourcesRes = await resourcesHandler.Handle(new GetWorkerResourcesQuery(_taskA.Id, 1, 20), CancellationToken.None);

        var resourceJson = JsonSerializer.Serialize(resourcesRes.Value.Items[0], CamelCaseJsonOptions);
        using var resourceDoc = JsonDocument.Parse(resourceJson);
        var resourceKeys = resourceDoc.RootElement.EnumerateObject().Select(p => p.Name).ToArray();

        // UT-WPT-039: Target plants allowlist ordered by plantId ASC
        var plantLow = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var plantHigh = Guid.Parse("40000000-0000-0000-0000-000000000002");
        _taskQueries.TargetPlantsResult = Result.Success(new PaginatedList<WorkerTargetPlantItemResponse>(
        [
            new WorkerTargetPlantItemResponse(plantLow, "POS-01", "ROW-01", "Zone 1"),
            new WorkerTargetPlantItemResponse(plantHigh, "POS-02", "ROW-01", "Zone 1")
        ], 2, 1, 20));

        var plantsHandler = new GetWorkerTargetPlantsQueryHandler(_taskQueries, _currentUser);
        var plantsRes = await plantsHandler.Handle(new GetWorkerTargetPlantsQuery(_taskA.Id, 1, 20), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(emptyPage.IsSuccess, Is.True);
            Assert.That(emptyPage.Value.Metadata.TotalCount, Is.EqualTo(0));
            Assert.That(emptyPage.Value.Metadata.TotalPages, Is.EqualTo(0));
            Assert.That(emptyPage.Value.Metadata.HasNextPage, Is.False);

            Assert.That(multiPage.IsSuccess, Is.True);
            Assert.That(multiPage.Value.Metadata.TotalCount, Is.EqualTo(55));
            Assert.That(multiPage.Value.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(multiPage.Value.Metadata.HasPreviousPage, Is.True);
            Assert.That(multiPage.Value.Metadata.HasNextPage, Is.True);
            Assert.That(multiPage.Value.Items[0].Id, Is.EqualTo(idTieA));

            Assert.That(outOfRange.IsSuccess, Is.True);
            Assert.That(outOfRange.Value.Items, Is.Empty);
            Assert.That(outOfRange.Value.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(outOfRange.Value.Metadata.HasPreviousPage, Is.True);
            Assert.That(outOfRange.Value.Metadata.HasNextPage, Is.False);

            Assert.That(resourcesRes.IsSuccess, Is.True);
            string[] expectedResourceKeys = ["inventoryItemId", "name", "unit", "plannedQuantity"];
            Assert.That(resourceKeys, Is.EquivalentTo(expectedResourceKeys));
            Assert.That(resourcesRes.Value.Items[0].InventoryItemId, Is.EqualTo(itemLow));
            Assert.That(resourcesRes.Value.Items[1].InventoryItemId, Is.EqualTo(itemHigh));

            Assert.That(plantsRes.IsSuccess, Is.True);
            Assert.That(plantsRes.Value.Items[0].PlantId, Is.EqualTo(plantLow));
            Assert.That(plantsRes.Value.Items[1].PlantId, Is.EqualTo(plantHigh));
        });
    }

    [Test]
    public async Task UT_WPT_040_GetOwnerRejoinRequests_OutOfRangePagePreservesFilteredCountAndActiveSpecification()
    {
        var reqActive = WorkerRejoinRequest.Create(
            Guid.NewGuid(), _taskA.Id, 1, "epoch-1", Guid.NewGuid(), WorkerSeatClass.Public,
            null, "Active", "0901111111", "recovery-kid-v2", Guid.NewGuid(), _now.AddMinutes(-1), _now.AddMinutes(14));
        var reqDenied = WorkerRejoinRequest.Create(
            Guid.NewGuid(), _taskA.Id, 1, "epoch-1", Guid.NewGuid(), WorkerSeatClass.Public,
            null, "Denied", "0902222222", "recovery-kid-v2", Guid.NewGuid(), _now.AddMinutes(-1), _now.AddMinutes(14));
        reqDenied.Deny(_ownerAlphaId, _now);
        _securityRepo.RejoinRequests.AddRange([reqActive, reqDenied]);

        var ownerUser = new FakeOwnerUser(_ownerAlphaId, Guid.NewGuid());
        var handler = new GetOwnerRejoinRequestsQueryHandler(
            _careTaskRepo,
            new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards },
            new OutOfRangeOwnerQueries(_securityRepo),
            ownerUser,
            _timeProvider);

        var result = await handler.Handle(new GetOwnerRejoinRequestsQuery(_taskA.Id, PageNumber: 2, PageSize: 20), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Is.Empty);
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(result.Value.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(result.Value.Metadata.HasPreviousPage, Is.True);
            Assert.That(result.Value.Metadata.HasNextPage, Is.False);
        });
    }

    [Test]
    public async Task UT_WPT_035_UT_WPT_041_UT_WPT_042_CompletionHistory_ValidatesPageAndVersionAndComputesInt64OrdinalRanges()
    {
        var validator = new GetWorkerCompletionHistoryQueryValidator();

        var p1NoVersion = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 20, null));
        var p1ValidVersion = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 20, _initialRowVersionBase64));
        var p1InvalidVersion = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 20, "invalid-base64"));
        var p2NoVersion = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 2, 20, null));
        var p2ValidVersion = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 2, 20, _initialRowVersionBase64));
        var p2SixBytes = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 2, 20, "AQIDBAUG"));
        var pageExceedsSafeInt = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, _maxSafeInt + 1, 20, _initialRowVersionBase64));
        var zeroPage = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 0, 20, null));
        var badPageSize = validator.TestValidate(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 101, null));

        // Int64 ordinal-range seeking (UT-WPT-042)
        var emptyDesc = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(0, 1, 20);
        var singleDesc = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(10, 1, 20);
        var multiDesc = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(50, 2, 20);
        var deepDesc = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(25_000, 502, 20);
        var outOfRangeDesc = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(50, 5, 20);
        var overflowGuard = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(50, long.MaxValue, 20);
        var ascRange = WorkerCompletionOrdinalRangeCalculator.CalculateAscendingRange(25_000, 502, 20);

        // Large safe Int64 pagination metadata (<= 2^53 - 1) without Int32 cast
        var maxSafePaged = new WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>(
            [],
            totalCount: _maxSafeInt,
            pageNumber: 500_000_000_000L,
            pageSize: 20);

        // Handler returns bounded projection ordered historyOrdinal DESC with HistoryRowVersion
        var items = new[]
        {
            new WorkerCompletionHistoryItemResponse(
                HistoryOrdinal: 1,
                CompletedAt: _now.AddDays(-1),
                CompletedByWorkerId: _workerId,
                ReworkRequestedAt: _now.AddHours(-12),
                PhotoCount: 2,
                CompletionNotes: new WorkerCompletionTextDescriptorResponse(false, 1),
                ReworkReason: new WorkerCompletionTextDescriptorResponse(false, 1)),
            new WorkerCompletionHistoryItemResponse(
                HistoryOrdinal: 0,
                CompletedAt: _now.AddDays(-2),
                CompletedByWorkerId: _workerId,
                ReworkRequestedAt: _now.AddDays(-1),
                PhotoCount: 1,
                CompletionNotes: new WorkerCompletionTextDescriptorResponse(true, 0),
                ReworkReason: new WorkerCompletionTextDescriptorResponse(false, 1))
        };
        _projectionQueries.HistoryResult = Result.Success(
            new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
                new WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>(items, 2, 1, 20),
                _initialRowVersionBase64));

        var handler = new GetWorkerCompletionHistoryQueryHandler(_projectionQueries, _currentUser);
        var handlerResult = await handler.Handle(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 20, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            p1NoVersion.ShouldNotHaveAnyValidationErrors();
            p1ValidVersion.ShouldNotHaveAnyValidationErrors();
            p2ValidVersion.ShouldNotHaveAnyValidationErrors();

            p1InvalidVersion.ShouldHaveValidationErrorFor(x => x.HistoryRowVersion)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);
            p2NoVersion.ShouldHaveValidationErrorFor(x => x.HistoryRowVersion)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired);
            p2SixBytes.ShouldHaveValidationErrorFor(x => x.HistoryRowVersion)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);
            pageExceedsSafeInt.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);
            zeroPage.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);
            badPageSize.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);

            Assert.That(emptyDesc.IsSuccess && emptyDesc.Value.IsEmpty, Is.True);
            Assert.That(singleDesc.IsSuccess && singleDesc.Value == new OrdinalSeekRange(false, 0, 0, 9), Is.True);
            Assert.That(multiDesc.IsSuccess && multiDesc.Value == new OrdinalSeekRange(false, 20, 10, 29), Is.True);
            Assert.That(deepDesc.IsSuccess && deepDesc.Value == new OrdinalSeekRange(false, 10_020, 14_960, 14_979), Is.True);
            Assert.That(outOfRangeDesc.IsSuccess && outOfRangeDesc.Value.IsEmpty, Is.True);
            Assert.That(overflowGuard.IsFailure, Is.True);
            Assert.That(overflowGuard.Error.Code, Is.EqualTo(WorkerPortalValidationCodes.PageNumberOutOfRange));
            Assert.That(ascRange.IsSuccess && ascRange.Value == new OrdinalSeekRange(false, 10_020, 10_020, 10_039), Is.True);

            Assert.That(maxSafePaged.Metadata.TotalCount, Is.EqualTo(_maxSafeInt));
            Assert.That(maxSafePaged.Metadata.TotalPages, Is.EqualTo(450_359_962_737_050L));
            Assert.That(maxSafePaged.Metadata.HasPreviousPage, Is.True);
            Assert.That(maxSafePaged.Metadata.HasNextPage, Is.True);

            Assert.That(handlerResult.IsSuccess, Is.True);
            Assert.That(handlerResult.Value.HistoryRowVersion, Is.EqualTo(_initialRowVersionBase64));
            Assert.That(handlerResult.Value.Payload.Items[0].HistoryOrdinal, Is.EqualTo(1));
            Assert.That(handlerResult.Value.Payload.Items[1].HistoryOrdinal, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_WPT_043_UT_WPT_044_CurrentCompletionAndSubresources_EnforceDescriptorsNullVsEmptyAndMandatoryVersion()
    {
        var photosValidator = new GetWorkerCurrentCompletionPhotosQueryValidator();
        var textValidator = new GetWorkerCurrentCompletionTextChunksQueryValidator();
        var histPhotosValidator = new GetWorkerHistoryCompletionPhotosQueryValidator();
        var histTextValidator = new GetWorkerHistoryCompletionTextChunksQueryValidator();

        var photosMissingRv = photosValidator.TestValidate(new GetWorkerCurrentCompletionPhotosQuery(_taskA.Id, null, 1, 20));
        var photosValid = photosValidator.TestValidate(new GetWorkerCurrentCompletionPhotosQuery(_taskA.Id, _initialRowVersionBase64, 1, 20));
        var textValidNotes = textValidator.TestValidate(new GetWorkerCurrentCompletionTextChunksQuery(_taskA.Id, "completionNotes", _initialRowVersionBase64, 1, 20));
        var textValidRework = textValidator.TestValidate(new GetWorkerCurrentCompletionTextChunksQuery(_taskA.Id, "reworkReason", _initialRowVersionBase64, 1, 20));
        var textInvalidField = textValidator.TestValidate(new GetWorkerCurrentCompletionTextChunksQuery(_taskA.Id, "invalidField", _initialRowVersionBase64, 1, 20));
        var textMissingRv = textValidator.TestValidate(new GetWorkerCurrentCompletionTextChunksQuery(_taskA.Id, "completionNotes", null, 1, 20));
        var histNegOrdinal = histPhotosValidator.TestValidate(new GetWorkerHistoryCompletionPhotosQuery(_taskA.Id, -1, _initialRowVersionBase64, 1, 20));
        var histTooLargeOrdinal = histTextValidator.TestValidate(new GetWorkerHistoryCompletionTextChunksQuery(_taskA.Id, _maxSafeInt + 1, "reworkReason", _initialRowVersionBase64, 1, 20));

        // UT-WPT-043 Case 1: Current completion with descriptors
        var summaryDto = new WorkerCurrentCompletionResponse(
            CompletedAt: _now,
            CompletedByWorkerId: _workerId,
            PhotoCount: 3,
            CompletionNotes: new WorkerCompletionTextDescriptorResponse(IsNull: false, ChunkCount: 2),
            ReworkReason: new WorkerCompletionTextDescriptorResponse(IsNull: false, ChunkCount: 1));
        _projectionQueries.CurrentCompletionResult = Result.Success(
            new WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>(summaryDto, _initialRowVersionBase64));

        var currentHandler = new GetWorkerCurrentCompletionQueryHandler(_projectionQueries, _currentUser);
        var resSummary = await currentHandler.Handle(new GetWorkerCurrentCompletionQuery(_taskA.Id), CancellationToken.None);

        // Case 2: Null vs empty string descriptor
        var nullVsEmptyDto = new WorkerCurrentCompletionResponse(
            CompletedAt: _now,
            CompletedByWorkerId: _workerId,
            PhotoCount: 1,
            CompletionNotes: new WorkerCompletionTextDescriptorResponse(IsNull: true, ChunkCount: 0),
            ReworkReason: new WorkerCompletionTextDescriptorResponse(IsNull: false, ChunkCount: 0));
        _projectionQueries.CurrentCompletionResult = Result.Success(
            new WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>(nullVsEmptyDto, _initialRowVersionBase64));
        var resNullVsEmpty = await currentHandler.Handle(new GetWorkerCurrentCompletionQuery(_taskA.Id), CancellationToken.None);

        // Case 3: Absent current completion on Ready dataset -> 200 OK with null payload
        _projectionQueries.CurrentCompletionResult = Result.Success(
            new WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>(null, _initialRowVersionBase64));
        var resAbsent = await currentHandler.Handle(new GetWorkerCurrentCompletionQuery(_taskA.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            photosMissingRv.ShouldHaveValidationErrorFor(x => x.HistoryRowVersion)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired);
            photosValid.ShouldNotHaveAnyValidationErrors();
            textValidNotes.ShouldNotHaveAnyValidationErrors();
            textValidRework.ShouldNotHaveAnyValidationErrors();
            textInvalidField.ShouldHaveValidationErrorFor(x => x.Field)
                .WithErrorCode(WorkerPortalValidationCodes.CompletionTextFieldInvalid);
            textMissingRv.ShouldHaveValidationErrorFor(x => x.HistoryRowVersion)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryRowVersionRequired);
            histNegOrdinal.ShouldHaveValidationErrorFor(x => x.HistoryOrdinal)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryOrdinalInvalid);
            histTooLargeOrdinal.ShouldHaveValidationErrorFor(x => x.HistoryOrdinal)
                .WithErrorCode(WorkerPortalValidationCodes.HistoryOrdinalInvalid);

            Assert.That(resSummary.IsSuccess, Is.True);
            Assert.That(resSummary.Value.Payload!.PhotoCount, Is.EqualTo(3));
            Assert.That(resSummary.Value.Payload.CompletionNotes, Is.EqualTo(new WorkerCompletionTextDescriptorResponse(false, 2)));
            Assert.That(resSummary.Value.Payload.ReworkReason, Is.EqualTo(new WorkerCompletionTextDescriptorResponse(false, 1)));

            Assert.That(resNullVsEmpty.IsSuccess, Is.True);
            Assert.That(resNullVsEmpty.Value.Payload!.CompletionNotes.IsNull, Is.True);
            Assert.That(resNullVsEmpty.Value.Payload.CompletionNotes.ChunkCount, Is.EqualTo(0));
            Assert.That(resNullVsEmpty.Value.Payload.ReworkReason.IsNull, Is.False);
            Assert.That(resNullVsEmpty.Value.Payload.ReworkReason.ChunkCount, Is.EqualTo(0));

            Assert.That(resAbsent.IsSuccess, Is.True);
            Assert.That(resAbsent.Value.Payload, Is.Null);
            Assert.That(resAbsent.Value.HistoryRowVersion, Is.EqualTo(_initialRowVersionBase64));
        });
    }

    #endregion

    #region UT-WPT-050..053: Revision Fencing, Rune Chunking, Candidate Policy & Raw Backfill Validation

    [Test]
    public async Task UT_WPT_050_CompletionRevision_IncrementsMonotonicallyOnPayloadMutationAndFailsClosedOnUnreadyProjection()
    {
        var task = CreateTask(_orchardId, _zoneAlpha, CareTaskExecutionMethod.Worker);
        Assert.That(task.CompletionRevision, Is.EqualTo(0L));

        task.Start(_now);
        Assert.That(task.CompletionRevision, Is.EqualTo(0L), "Start must not alter CompletionRevision.");

        task.AddProgress(_workerId, _now.AddMinutes(1), "Progress note", ProgressIssue.None);
        Assert.That(task.CompletionRevision, Is.EqualTo(0L), "AddProgress must not alter CompletionRevision.");

        var complete1 = task.ReportCompletion(_now.AddMinutes(2), [Guid.NewGuid()], "Done 1", _workerId);
        Assert.That(complete1.IsSuccess, Is.True);
        Assert.That(task.CompletionRevision, Is.EqualTo(1L));

        var rework1 = task.RequestRework(_ownerAlphaId, _ownerAlphaId, "Fix watering", _now.AddMinutes(3));
        Assert.That(rework1.IsSuccess, Is.True);
        Assert.That(task.CompletionRevision, Is.EqualTo(2L));

        // Handler propagates ProjectionUnavailable when head is NotReady or revision mismatched
        _projectionQueries.HistoryResult = Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
            WorkerPortalErrors.ProjectionUnavailable);
        var historyHandler = new GetWorkerCompletionHistoryQueryHandler(_projectionQueries, _currentUser);
        var unreadyRes = await historyHandler.Handle(new GetWorkerCompletionHistoryQuery(_taskA.Id, 1, 20, null), CancellationToken.None);

        Assert.That(unreadyRes.IsFailure && unreadyRes.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
    }

    [Test]
    public void UT_WPT_051_WorkerCompletionTextChunker_ChunksUpTo2048UnicodeScalarsWithoutSplittingSurrogatePairs()
    {
        // 1) 5000-char exact text -> <= 2048 scalars/chunk & lossless reconstruction without trim/CRLF normalization
        var ascii5000 = "  line1\r\n" + new string('A', 4989) + "  \n";
        var asciiRes = WorkerCompletionTextChunker.Chunk(ascii5000);

        // 2) Emoji surrogate pair placed at scalar index 2047..2048 so naive 2048 char split would bisect UTF-16 pair
        var withSurrogateAtBoundary = new string('B', 2047) + "\U0001F600" + "trailing";
        var surrogateRes = WorkerCompletionTextChunker.Chunk(withSurrogateAtBoundary);

        // 3) Null vs empty string
        var nullRes = WorkerCompletionTextChunker.Chunk(null);
        var emptyRes = WorkerCompletionTextChunker.Chunk(string.Empty);

        // 4) Unpaired surrogate fails closed without silent replacement character
        var unpairedRes = WorkerCompletionTextChunker.Chunk("bad-\uD800-text");

        Assert.Multiple(() =>
        {
            Assert.That(asciiRes.IsSuccess, Is.True);
            Assert.That(asciiRes.Value.IsNull, Is.False);
            Assert.That(asciiRes.Value.ChunkCount, Is.EqualTo(asciiRes.Value.Chunks.Count));
            Assert.That(asciiRes.Value.Chunks.Select((c, idx) => (c.ChunkOrdinal, idx)).All(x => x.ChunkOrdinal == x.idx), Is.True);
            Assert.That(asciiRes.Value.Chunks.All(c => c.Text.EnumerateRunes().Count() <= 2048), Is.True);
            Assert.That(string.Concat(asciiRes.Value.Chunks.Select(c => c.Text)), Is.EqualTo(ascii5000));

            Assert.That(surrogateRes.IsSuccess, Is.True);
            Assert.That(surrogateRes.Value.Chunks, Has.Count.EqualTo(2));
            Assert.That(surrogateRes.Value.Chunks[0].Text.EnumerateRunes().Count(), Is.EqualTo(2047));
            Assert.That(surrogateRes.Value.Chunks[1].Text, Is.EqualTo("\U0001F600trailing"));
            Assert.That(surrogateRes.Value.Chunks.All(c => IsValidUtf16(c.Text)), Is.True);
            Assert.That(string.Concat(surrogateRes.Value.Chunks.Select(c => c.Text)), Is.EqualTo(withSurrogateAtBoundary));

            Assert.That(nullRes.IsSuccess, Is.True);
            Assert.That(nullRes.Value.IsNull, Is.True);
            Assert.That(nullRes.Value.ChunkCount, Is.EqualTo(0));
            Assert.That(nullRes.Value.Chunks, Is.Empty);

            Assert.That(emptyRes.IsSuccess, Is.True);
            Assert.That(emptyRes.Value.IsNull, Is.False);
            Assert.That(emptyRes.Value.ChunkCount, Is.EqualTo(0));
            Assert.That(emptyRes.Value.Chunks, Is.Empty);

            Assert.That(unpairedRes.IsFailure, Is.True);
            Assert.That(unpairedRes.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
        });
    }

    [Test]
    public void UT_WPT_052_CareTaskCompletionDataset_EnforcesBuildingSealedValidatedPublishedAndAbortedTransitions()
    {
        var dataset = CareTaskCompletionDataset.CreateBuilding(_taskA.Id, sourceCompletionRevision: 1, _now);

        Assert.Multiple(() =>
        {
            Assert.That(dataset.State, Is.EqualTo(CompletionDatasetState.Building));
            Assert.That(dataset.CanStageBatchWrite().IsSuccess, Is.True);
            Assert.That(dataset.ValidateAndMarkValidated("digest-1", "v1", 0, true).IsFailure, Is.True, "Cannot validate directly from Building.");
            Assert.That(dataset.Publish(_taskA.Id, "digest-1", _now).IsFailure, Is.True, "Cannot publish directly from Building.");
        });

        var sealRes = dataset.Seal();
        Assert.Multiple(() =>
        {
            Assert.That(sealRes.IsSuccess, Is.True);
            Assert.That(dataset.State, Is.EqualTo(CompletionDatasetState.Sealed));
            Assert.That(dataset.CanStageBatchWrite().IsFailure, Is.True, "Writes must be rejected once Sealed.");
        });

        var validateRes = dataset.ValidateAndMarkValidated("digest-1", "v1", historyCount: 1, hasCurrent: true);
        Assert.Multiple(() =>
        {
            Assert.That(validateRes.IsSuccess, Is.True);
            Assert.That(dataset.State, Is.EqualTo(CompletionDatasetState.Validated));
            Assert.That(dataset.CanPublish(Guid.NewGuid(), "digest-1").IsFailure, Is.True, "Foreign task cannot publish candidate.");
            Assert.That(dataset.CanPublish(_taskA.Id, "wrong-digest").IsFailure, Is.True, "Mismatched manifest cannot publish candidate.");
            Assert.That(dataset.CanPublish(_taskA.Id, "digest-1").IsSuccess, Is.True);
        });

        // Aborted candidate rejects publish and cannot reuse prior validation manifest
        var abortedDataset = CareTaskCompletionDataset.CreateBuilding(_taskA.Id, sourceCompletionRevision: 1, _now);
        abortedDataset.Seal();
        abortedDataset.ValidateAndMarkValidated("digest-2", "v1", historyCount: 0, hasCurrent: true);
        abortedDataset.Abort();

        Assert.Multiple(() =>
        {
            Assert.That(abortedDataset.State, Is.EqualTo(CompletionDatasetState.Aborted));
            Assert.That(abortedDataset.Publish(_taskA.Id, "digest-2", _now).IsFailure, Is.True);
        });
    }

    [TestCase("current", "PhotoAttachmentIds")]
    [TestCase("Current", "photoAttachmentIds")]
    public void RawCompletionPayloadValidator_RejectsNamesThatTheConverterWouldIgnore(string current, string photos)
    {
        var json = $$"""{"{{current}}":{"CompletedAt":"2026-11-25T10:00:00+00:00","{{photos}}":[]},"History":[]}""";

        var report = RawCompletionPayloadValidator.ValidateRawJson(json);

        Assert.That(report.IsValid, Is.False);
        Assert.That(report.Defects, Does.Contain(RawCompletionValidationDefectKind.SchemaOrTypeMismatch));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RawCompletionPayloadValidator_RejectsInvalidUnicodeWithoutThrowing(bool escaped)
    {
        var invalid = escaped ? "\\uD800" : new string('\uD800', 1);
        var json = $$"""{"Current":{"CompletedAt":"2026-11-25T10:00:00+00:00","CompletionNotes":"{{invalid}}","PhotoAttachmentIds":[]},"History":[]}""";

        var report = RawCompletionPayloadValidator.ValidateRawJson(json);

        Assert.That(report.IsValid, Is.False);
        Assert.That(report.Defects, Does.Contain(RawCompletionValidationDefectKind.InvalidTextSurrogate));
    }

    [Test]
    public void UT_WPT_053_RawCompletionPayloadValidator_DetectsDuplicateJsonKeysTypeMismatchAndRawPhotoDefectsWithoutRestore()
    {
        var validPhotoId = Guid.NewGuid();
        var validJson = $$"""
            {
              "Current": {
                "CompletedAt": "2026-11-25T10:00:00+00:00",
                "CompletedByWorkerId": "{{_workerId}}",
                "CompletionNotes": "Done cleanly",
                "PhotoAttachmentIds": ["{{validPhotoId}}"],
                "ReworkReason": null,
                "ReworkRequestedAt": null,
                "ReworkRequestedByUserId": null
              },
              "History": []
            }
            """;

        var duplicatePropertyJson = $$"""
            {
              "Current": {
                "CompletedAt": "2026-11-25T10:00:00+00:00",
                "CompletedByWorkerId": "{{_workerId}}",
                "CompletionNotes": "First",
                "CompletionNotes": "Overwrite",
                "PhotoAttachmentIds": ["{{validPhotoId}}"],
                "ReworkReason": null,
                "ReworkRequestedAt": null,
                "ReworkRequestedByUserId": null
              },
              "History": []
            }
            """;

        var emptyPhotoAndDuplicatePhotoJson = $$"""
            {
              "Current": {
                "CompletedAt": "2026-11-25T10:00:00+00:00",
                "CompletedByWorkerId": "{{_workerId}}",
                "CompletionNotes": "Raw photo defects",
                "PhotoAttachmentIds": ["{{Guid.Empty}}", "{{validPhotoId}}", "{{validPhotoId}}"],
                "ReworkReason": null,
                "ReworkRequestedAt": null,
                "ReworkRequestedByUserId": null
              },
              "History": []
            }
            """;

        var wrongTypeJson = """
            {
              "Current": {
                "CompletedAt": 12345,
                "PhotoAttachmentIds": "not-an-array"
              },
              "History": []
            }
            """;

        var validReport = RawCompletionPayloadValidator.ValidateRawJson(validJson);
        var dupReport = RawCompletionPayloadValidator.ValidateRawJson(duplicatePropertyJson);
        var photoDefectReport = RawCompletionPayloadValidator.ValidateRawJson(emptyPhotoAndDuplicatePhotoJson);
        var wrongTypeReport = RawCompletionPayloadValidator.ValidateRawJson(wrongTypeJson);

        Assert.Multiple(() =>
        {
            Assert.That(validReport.IsValid, Is.True);
            Assert.That(validReport.Defects, Is.Empty);

            Assert.That(dupReport.IsValid, Is.False);
            Assert.That(dupReport.Defects, Does.Contain(RawCompletionValidationDefectKind.DuplicateJsonProperty));

            Assert.That(photoDefectReport.IsValid, Is.False);
            Assert.That(photoDefectReport.Defects, Does.Contain(RawCompletionValidationDefectKind.EmptyPhotoGuid));
            Assert.That(photoDefectReport.Defects, Does.Contain(RawCompletionValidationDefectKind.DuplicatePhotoGuid));

            Assert.That(wrongTypeReport.IsValid, Is.False);
            Assert.That(wrongTypeReport.Defects, Does.Contain(RawCompletionValidationDefectKind.SchemaOrTypeMismatch));
        });
    }

    private static bool IsValidUtf16(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done || consumed <= 0)
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    #endregion

    #region Private Test Doubles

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

    private sealed class FakeOwnerUser(Guid ownerId, Guid sessionId) : ICurrentUser
    {
        public Guid Id => ownerId;
        public Guid? IdOrNull => ownerId;
        public Guid SessionId => sessionId;
        public ActorContext ActorContext => ActorContext.User(ownerId, sessionId);
        public bool IsInRole(string role) => true;
    }

    private sealed class OutOfRangeOwnerQueries(FakeWorkerSecurityRepository securityRepo) : IWorkerPortalQueries
    {
        public Task<PaginatedList<WorkerRejoinRequestItemResponse>> GetOwnerRejoinRequestsAsync(
            Guid taskId,
            Guid ownerId,
            int pageNumber,
            int pageSize,
            DateTimeOffset utcNow,
            CancellationToken ct = default)
        {
            var filteredCount = WorkerRejoinQueueSpecification.FilterAndOrder(
                securityRepo.RejoinRequests.Where(r => r.CareTaskId == taskId),
                activeGeneration: 1,
                restoreEpoch: "epoch-1",
                utcNow).Count();

            return Task.FromResult(new PaginatedList<WorkerRejoinRequestItemResponse>([], filteredCount, pageNumber, pageSize));
        }
    }

    private sealed class FakeWorkerPortalTaskQueries : IWorkerPortalTaskQueries
    {
        public Result<WorkerTaskDetailResponse> TaskDetailResult { get; set; } =
            Result.Failure<WorkerTaskDetailResponse>(WorkerPortalErrors.ProjectionUnavailable);

        public Result<PaginatedList<WorkerProgressUpdateItemResponse>> ProgressUpdatesResult { get; set; } =
            Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>([], 0, 1, 20));

        public Result<PaginatedList<WorkerResourceItemResponse>> ResourcesResult { get; set; } =
            Result.Success(new PaginatedList<WorkerResourceItemResponse>([], 0, 1, 20));

        public Result<PaginatedList<WorkerTargetPlantItemResponse>> TargetPlantsResult { get; set; } =
            Result.Success(new PaginatedList<WorkerTargetPlantItemResponse>([], 0, 1, 20));

        public Task<Result<WorkerTaskDetailResponse>> GetTaskDetailAsync(WorkerTaskActorContext actor, CancellationToken ct = default)
            => Task.FromResult(TaskDetailResult);

        public Task<Result<PaginatedList<WorkerProgressUpdateItemResponse>>> GetProgressUpdatesAsync(
            WorkerTaskActorContext actor, int pageNumber, int pageSize, CancellationToken ct = default)
            => Task.FromResult(ProgressUpdatesResult);

        public Task<Result<PaginatedList<WorkerResourceItemResponse>>> GetResourcesAsync(
            WorkerTaskActorContext actor, int pageNumber, int pageSize, CancellationToken ct = default)
            => Task.FromResult(ResourcesResult);

        public Task<Result<PaginatedList<WorkerTargetPlantItemResponse>>> GetTargetPlantsAsync(
            WorkerTaskActorContext actor, int pageNumber, int pageSize, CancellationToken ct = default)
            => Task.FromResult(TargetPlantsResult);
    }

    private sealed class FakeWorkerCompletionProjectionQueries : IWorkerCompletionProjectionQueries
    {
        public Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>> HistoryResult { get; set; } =
            Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);

        public Result<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>> CurrentCompletionResult { get; set; } =
            Result.Failure<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>(
                WorkerPortalErrors.ProjectionUnavailable);

        public Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>> PhotosResult { get; set; } =
            Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);

        public Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>> TextChunksResult { get; set; } =
            Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);

        public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>> GetCompletionHistoryAsync(
            WorkerTaskActorContext actor, long pageNumber, int pageSize, string? historyRowVersion, CancellationToken ct = default)
            => Task.FromResult(HistoryResult);

        public Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>> GetCurrentCompletionAsync(
            WorkerTaskActorContext actor, CancellationToken ct = default)
            => Task.FromResult(CurrentCompletionResult);

        public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetCurrentCompletionPhotosAsync(
            WorkerTaskActorContext actor, long pageNumber, int pageSize, string historyRowVersion, CancellationToken ct = default)
            => Task.FromResult(PhotosResult);

        public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetCurrentCompletionTextChunksAsync(
            WorkerTaskActorContext actor, string field, long pageNumber, int pageSize, string historyRowVersion, CancellationToken ct = default)
            => Task.FromResult(TextChunksResult);

        public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetHistoryCompletionPhotosAsync(
            WorkerTaskActorContext actor, long historyOrdinal, long pageNumber, int pageSize, string historyRowVersion, CancellationToken ct = default)
            => Task.FromResult(PhotosResult);

        public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetHistoryCompletionTextChunksAsync(
            WorkerTaskActorContext actor, long historyOrdinal, string field, long pageNumber, int pageSize, string historyRowVersion, CancellationToken ct = default)
            => Task.FromResult(TextChunksResult);
    }

    private sealed class FakeWorkerSecurityRepository(DateTimeOffset utcNow) : IWorkerSecurityRepository
    {
        public WorkerSecurityRoot SecurityRoot { get; } = WorkerSecurityRoot.Create("dep-test", "epoch-1", utcNow);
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
            => Task.FromResult(false);

        public Task AddRejoinRequestAsync(WorkerRejoinRequest request, CancellationToken ct = default)
        {
            RejoinRequests.Add(request);
            return Task.CompletedTask;
        }

        public Task InvalidateGenerationCredentialsAsync(Guid taskId, int generation, DateTimeOffset nowUtc, string reason, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task RevokeWorkerTaskSessionsForWorkerAsync(Guid taskId, Guid workerId, DateTimeOffset nowUtc, string reason, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task InvalidateCompetingApprovedGrantsAsync(Guid taskId, int generation, Guid workerId, Guid redeemedRequestId, DateTimeOffset nowUtc, CancellationToken ct = default)
            => Task.CompletedTask;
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

    #endregion
}
