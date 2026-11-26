using System.Reflection;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Findings.Commands.CreateCorrectiveCareTask;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Findings;

[TestFixture]
public sealed class CreateCorrectiveCareTaskTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly TodayInVietnam = new(2026, 11, 23);
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);
    private static readonly byte[] InitialTokenBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] RotatedTokenBytes = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly byte[] StaleTokenBytes = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly string InitialTokenBase64 = Convert.ToBase64String(InitialTokenBytes);
    private static readonly string RotatedTokenBase64 = Convert.ToBase64String(RotatedTokenBytes);
    private static readonly string StaleTokenBase64 = Convert.ToBase64String(StaleTokenBytes);
    private static readonly string[] ExpectedShortageWarningFields =
    [
        nameof(CorrectiveResourceShortageWarningDto.InventoryItemId),
        nameof(CorrectiveResourceShortageWarningDto.ShortageQuantity)
    ];

    private Guid _ownerAId;
    private Guid _ownerBId;
    private MemberOrchard _primaryOrchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zoneNorth = null!;
    private Zone _foreignZone = null!;
    private InventoryItem _materialItem = null!;
    private InventoryItem _reusableToolItem = null!;
    private InventoryItem _foreignInventoryItem = null!;

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private TrackingFindingRepository _findingRepo = null!;
    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeInventoryItemRepository _inventoryRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private CountingTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerAId = Guid.NewGuid();
        _ownerBId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerAId);
        _clientIpProvider = new FakeClientIpProvider("127.0.0.1");
        _timeProvider = new CountingTimeProvider(FixedUtcNow);

        _orchardRepo = new FakeMemberOrchardRepository();
        _findingRepo = new TrackingFindingRepository();
        _careTaskRepo = new FakeCareTaskRepository();
        _inventoryRepo = new FakeInventoryItemRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _primaryOrchard = MemberOrchard.Create("ORC-A", "Primary Orchard", "Ben Tre");
        _primaryOrchard.AssignOwner(_ownerAId);
        _orchardRepo.Orchards.Add(_primaryOrchard);

        _foreignOrchard = MemberOrchard.Create("ORC-B", "Foreign Orchard", "Tien Giang");
        _foreignOrchard.AssignOwner(_ownerBId);
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _zoneNorth = Zone.Create(_primaryOrchard.Id, "ZN-01", "Zone North", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _foreignZone = Zone.Create(_foreignOrchard.Id, "ZN-F1", "Foreign Zone", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        var unitId = Guid.NewGuid();
        _materialItem = InventoryItem.CreateConsumableMaterial(_primaryOrchard.Id, "Bio-Fungicide", unitId).Value;
        _materialItem.RecordStockReceipt(5m, 100_000m, FixedUtcNow.AddDays(-2));
        _inventoryRepo.Items.Add(_materialItem);

        _reusableToolItem = InventoryItem.CreateReusableTool(_primaryOrchard.Id, "Backpack Sprayer", unitId).Value;
        _reusableToolItem.RecordToolPurchase(5, 500_000m, FixedUtcNow.AddDays(-2));
        _inventoryRepo.Items.Add(_reusableToolItem);

        _foreignInventoryItem = InventoryItem.CreateConsumableMaterial(_foreignOrchard.Id, "Foreign Fertilizer", unitId).Value;
        _foreignInventoryItem.RecordStockReceipt(10m, 50_000m, FixedUtcNow.AddDays(-2));
        _inventoryRepo.Items.Add(_foreignInventoryItem);
    }

    [Test]
    public async Task UT_CRV_001_CreateCorrective_OnOpenMonitoring_TransitionsToUnderTreatmentAndInheritsZoneTarget()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateHandler();

        var command = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam.AddDays(1),
            "Bio-fungicide spray",
            "Spray lower canopy",
            "Weather clear",
            InitialTokenBase64,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(1));
            Assert.That(_careTaskRepo.Tasks, Has.Count.EqualTo(1));

            var task = _careTaskRepo.Tasks[0];
            Assert.That(task.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(task.TargetZoneId, Is.EqualTo(_zoneNorth.Id));
            Assert.That(task.FindingId, Is.EqualTo(finding.Id));
            Assert.That(task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));

            Assert.That(result.Value.Id, Is.EqualTo(task.Id));
            Assert.That(result.Value.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(result.Value.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(result.Value.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(result.Value.TargetZoneId, Is.EqualTo(_zoneNorth.Id));
            Assert.That(result.Value.FindingId, Is.EqualTo(finding.Id));
            Assert.That(result.Value.ChosenTreatment, Is.EqualTo("Bio-fungicide spray"));
            Assert.That(result.Value.ShortageWarnings, Is.Empty);
        });
    }

    [Test]
    public async Task UT_CRV_002_CreateCorrective_OnUnderTreatment_InvokesTouchRowVersionAndCreatesSecondTask()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var existingTask = CareTask.CreateCorrective(
            _primaryOrchard.Id,
            finding.Id,
            "Initial treatment",
            CareTaskTargetScope.Zone,
            TodayInVietnam,
            finding: finding,
            targetZoneId: _zoneNorth.Id,
            targetZone: _zoneNorth).Value;
        _careTaskRepo.Tasks.Add(existingTask);

        var handler = CreateHandler();
        var command = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam.AddDays(2),
            "Follow-up foliar spray",
            null,
            null,
            InitialTokenBase64,
            []);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(1));
            Assert.That(_findingRepo.LastExpectedRowVersion, Is.EqualTo(InitialTokenBytes));
            Assert.That(_careTaskRepo.Tasks, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task UT_CRV_003_CreateCorrective_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var openFinding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var resolvedFinding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateHandler();

        var subcaseA = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                openFinding.Id,
                TodayInVietnam.AddDays(1),
                "Spray",
                null,
                null,
                StaleTokenBase64,
                null),
            CancellationToken.None);

        var subcaseB = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                resolvedFinding.Id,
                TodayInVietnam.AddDays(1),
                "Spray",
                null,
                null,
                StaleTokenBase64,
                null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(subcaseA.IsFailure, Is.True);
            Assert.That(subcaseA.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(subcaseB.IsFailure, Is.True);
            Assert.That(subcaseB.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(subcaseB.Error.Code, Is.Not.EqualTo(FindingErrors.AlreadyResolved.Code));
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_CRV_004_CreateCorrective_ResolvedWithMatchingToken_ReturnsAlreadyResolved()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                finding.Id,
                TodayInVietnam.AddDays(1),
                "Treatment",
                null,
                null,
                InitialTokenBase64,
                null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.AlreadyResolved.Code));
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
        });
    }

    [Test]
    public async Task UT_CRV_005_CreateCorrectiveValidator_DateTokenTreatmentInstructionsAndNotesBounds()
    {
        var validator = new CreateCorrectiveCareTaskCommandValidator(_timeProvider);
        var baseCmd = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            Guid.NewGuid(),
            TodayInVietnam,
            "Valid treatment",
            null,
            null,
            InitialTokenBase64,
            null);

        var missingDate = await validator.ValidateAsync(baseCmd with { ExecutionDate = null });
        var pastDate = await validator.ValidateAsync(baseCmd with { ExecutionDate = TodayInVietnam.AddDays(-1) });
        var todayValid = await validator.ValidateAsync(baseCmd with { ExecutionDate = TodayInVietnam });
        var nullToken = await validator.ValidateAsync(baseCmd with { FindingRowVersion = null });
        var badToken = await validator.ValidateAsync(baseCmd with { FindingRowVersion = "bad!" });
        var nullTreatment = await validator.ValidateAsync(baseCmd with { ChosenTreatment = null });
        var blankTreatment = await validator.ValidateAsync(baseCmd with { ChosenTreatment = "   " });
        var longTreatment = await validator.ValidateAsync(baseCmd with { ChosenTreatment = new string('t', 501) });
        var longInstructions = await validator.ValidateAsync(baseCmd with { WorkInstructions = $"  {new string('w', 2001)}  " });
        var longNotes = await validator.ValidateAsync(baseCmd with { Notes = $"  {new string('n', 1001)}  " });

        Assert.Multiple(() =>
        {
            Assert.That(missingDate.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.ExecutionDateRequired), Is.True);
            Assert.That(pastDate.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.ExecutionDatePastDateNotAllowed), Is.True);
            Assert.That(todayValid.IsValid, Is.True);
            Assert.That(nullToken.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.FindingRowVersionRequired), Is.True);
            Assert.That(badToken.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.FindingRowVersionInvalidFormat), Is.True);
            Assert.That(nullTreatment.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.TreatmentRequired), Is.True);
            Assert.That(blankTreatment.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.TreatmentRequired), Is.True);
            Assert.That(longTreatment.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.TreatmentTooLong), Is.True);
            Assert.That(longInstructions.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.WorkInstructionsTooLong), Is.True);
            Assert.That(longNotes.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.NotesTooLong), Is.True);
        });
    }

    [Test]
    public async Task UT_CRV_006_CreateCorrectiveValidator_PlannedResourcesMatrixAndDecimal18Scale4Bounds()
    {
        var validator = new CreateCorrectiveCareTaskCommandValidator(_timeProvider);
        var baseCmd = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            Guid.NewGuid(),
            TodayInVietnam,
            "Valid treatment",
            null,
            null,
            InitialTokenBase64,
            null);

        var itemId = Guid.NewGuid();
        var nullArray = await validator.ValidateAsync(baseCmd with { PlannedResources = null });
        var emptyArray = await validator.ValidateAsync(baseCmd with { PlannedResources = [] });
        var nullElement = await validator.ValidateAsync(baseCmd with { PlannedResources = [null] });
        var emptyItemId = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(Guid.Empty, 1m)]
        });
        var duplicateItem = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources =
            [
                new CorrectivePlannedResourceInput(itemId, 1m),
                new CorrectivePlannedResourceInput(itemId, 2m)
            ]
        });
        var zeroQty = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(itemId, 0m)]
        });
        var negativeQty = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(itemId, -1m)]
        });
        var scale5Qty = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(itemId, 1.23456m)]
        });
        var overflowQty = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(itemId, 100_000_000_000_000.0000m)]
        });
        var validDecimal = await validator.ValidateAsync(baseCmd with
        {
            PlannedResources = [new CorrectivePlannedResourceInput(itemId, 12.3450m)]
        });

        Assert.Multiple(() =>
        {
            Assert.That(nullArray.IsValid, Is.True);
            Assert.That(emptyArray.IsValid, Is.True);
            Assert.That(nullElement.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesElementRequired), Is.True);
            Assert.That(emptyItemId.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesItemIdRequired), Is.True);
            Assert.That(duplicateItem.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesDuplicateItem), Is.True);
            Assert.That(zeroQty.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesInvalidQuantity), Is.True);
            Assert.That(negativeQty.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesInvalidQuantity), Is.True);
            Assert.That(scale5Qty.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesInvalidQuantity), Is.True);
            Assert.That(overflowQty.Errors.Any(e => e.ErrorCode == CareTaskValidationCodes.PlannedResourcesInvalidQuantity), Is.True);
            Assert.That(validDecimal.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_CRV_007_CreateCorrective_FractionalReusableToolPostDbLoad_ReturnsInvalidResourceQuantity()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateHandler();

        var command = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam.AddDays(1),
            "Spray with tool",
            null,
            null,
            InitialTokenBase64,
            [new CorrectivePlannedResourceInput(_reusableToolItem.Id, 1.5m)]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity.Code));
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
        });
    }

    [Test]
    public async Task UT_CRV_008_CreateCorrective_MaterialShortage_ReservesAndReturns2FieldWarning()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateHandler();

        var command = new CreateCorrectiveCareTaskCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam.AddDays(1),
            "Bio-fungicide application",
            null,
            null,
            InitialTokenBase64,
            [new CorrectivePlannedResourceInput(_materialItem.Id, 8m)]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_materialItem.ReservedQuantity, Is.EqualTo(8m));
            Assert.That(result.Value.ShortageWarnings, Has.Count.EqualTo(1));

            var warning = result.Value.ShortageWarnings[0];
            Assert.That(warning.InventoryItemId, Is.EqualTo(_materialItem.Id));
            Assert.That(warning.ShortageQuantity, Is.EqualTo(3m));

            var warningProperties = warning.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
            Assert.That(warningProperties.Select(p => p.Name), Is.EquivalentTo(ExpectedShortageWarningFields));
        });
    }

    [Test]
    public async Task UT_CRV_009_CreateCorrective_ReturnsDeferredOwnCommitUpdatedFindingRowVersion()
    {
        var finding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                finding.Id,
                TodayInVietnam.AddDays(1),
                "Token rotation check",
                null,
                null,
                InitialTokenBase64,
                null),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);

        // Simulate SaveChanges updating Finding.RowVersion after SQL Server commit before response serialization.
        TrackingFindingRepository.SetRowVersion(finding, RotatedTokenBytes);

        Assert.That(result.Value.UpdatedFindingRowVersion, Is.EqualTo(RotatedTokenBase64));
    }

    [Test]
    public async Task UT_CRV_010_CreateCorrective_ForeignInventoryItemOrForeignFinding_Returns404MaskedErrors()
    {
        var ownedFinding = SeedZoneFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var foreignFinding = SeedZoneFinding(_foreignOrchard.Id, _foreignZone, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateHandler();

        var foreignItemResult = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                ownedFinding.Id,
                TodayInVietnam.AddDays(1),
                "Apply foreign material",
                null,
                null,
                InitialTokenBase64,
                [new CorrectivePlannedResourceInput(_foreignInventoryItem.Id, 2m)]),
            CancellationToken.None);

        var foreignFindingResult = await handler.Handle(
            new CreateCorrectiveCareTaskCommand(
                _primaryOrchard.Id,
                foreignFinding.Id,
                TodayInVietnam.AddDays(1),
                "Foreign finding task",
                null,
                null,
                InitialTokenBase64,
                null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignItemResult.IsFailure, Is.True);
            Assert.That(foreignItemResult.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));

            Assert.That(foreignFindingResult.IsFailure, Is.True);
            Assert.That(foreignFindingResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));

            Assert.That(_careTaskRepo.Tasks, Is.Empty);
            Assert.That(_foreignInventoryItem.ReservedQuantity, Is.EqualTo(0m));
        });
    }

    private CreateCorrectiveCareTaskCommandHandler CreateHandler() =>
        new(
            _orchardRepo,
            _findingRepo,
            _careTaskRepo,
            _inventoryRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    private Finding SeedZoneFinding(Guid orchardId, Zone zone, FindingStatus status, byte[] rowVersion)
    {
        var finding = Finding.Create(
            orchardId,
            TodayInVietnam.AddDays(-2),
            InspectionScope.Zone,
            "Leaf abnormality",
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        if (status == FindingStatus.UnderTreatment)
        {
            finding.MarkUnderTreatment();
        }
        else if (status == FindingStatus.Resolved)
        {
            finding.Resolve(TodayInVietnam.AddDays(-1));
        }

        typeof(Finding).GetProperty(nameof(Finding.AffectedZone))!.SetValue(finding, zone);
        TrackingFindingRepository.SetRowVersion(finding, rowVersion);
        _findingRepo.Findings.Add(finding);
        return finding;
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private sealed class TrackingFindingRepository : IFindingRepository
    {
        public List<Finding> Findings { get; } = [];
        public int TouchRowVersionCallCount { get; private set; }
        public byte[]? LastExpectedRowVersion { get; private set; }

        public Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task AddAsync(Finding finding, CancellationToken ct = default)
        {
            Findings.Add(finding);
            return Task.CompletedTask;
        }

        public void TouchRowVersion(Finding finding, byte[] expectedRowVersion)
        {
            TouchRowVersionCallCount++;
            LastExpectedRowVersion = [.. expectedRowVersion];
        }

        public static void SetRowVersion(Finding finding, byte[] rowVersion) =>
            typeof(Finding).GetProperty(nameof(Finding.RowVersion))!.SetValue(finding, rowVersion.ToArray());
    }
}
