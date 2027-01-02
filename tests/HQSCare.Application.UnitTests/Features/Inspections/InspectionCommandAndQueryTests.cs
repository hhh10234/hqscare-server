using System.Reflection;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Inspections;
using HQSCare.Application.Features.Inspections.Commands.CreateInspection;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Application.Features.Inspections.Queries.GetInspectionById;
using HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Inspections.Validation;

namespace HQSCare.Application.UnitTests.Features.Inspections;

[TestFixture]
public sealed class InspectionCommandAndQueryTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly TodayInVietnam = new(2026, 11, 23);
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);

    private Guid _ownerAId;
    private Guid _ownerBId;
    private MemberOrchard _primaryOrchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zoneNorth = null!;
    private Zone _foreignZone = null!;
    private PlantingRow _row1 = null!;
    private Plant _plant1 = null!;
    private CareAction _ownedCareAction = null!;
    private CareAction _foreignCareAction = null!;
    private CareAction _missingStageCareAction = null!;

    private TrackingMemberOrchardRepository _orchardRepo = null!;
    private TrackingZoneRepository _zoneRepo = null!;
    private TrackingPlantingRowRepository _rowRepo = null!;
    private TrackingPlantRepository _plantRepo = null!;
    private FakeCareActionRepository _careActionRepo = null!;
    private FakeInspectionResultRepository _inspectionRepo = null!;
    private FakeInspectionQueries _inspectionQueries = null!;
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

        _orchardRepo = new TrackingMemberOrchardRepository();
        _zoneRepo = new TrackingZoneRepository();
        _rowRepo = new TrackingPlantingRowRepository();
        _plantRepo = new TrackingPlantRepository();
        _careActionRepo = new FakeCareActionRepository();
        _inspectionRepo = new FakeInspectionResultRepository();
        _inspectionQueries = new FakeInspectionQueries();
        _historyRepo = new FakeChangeHistoryRepository();

        _primaryOrchard = MemberOrchard.Create("Primary Orchard", "Ben Tre");
        _primaryOrchard.AssignOwner(_ownerAId);
        _orchardRepo.Orchards.Add(_primaryOrchard);

        _foreignOrchard = MemberOrchard.Create("Foreign Orchard", "Tien Giang");
        _foreignOrchard.AssignOwner(_ownerBId);
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _zoneNorth = Zone.Create(_primaryOrchard.Id, "Zone North", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _foreignZone = Zone.Create(_foreignOrchard.Id, "Foreign Zone", CreatePolygon(106.2, 10.2, 106.3, 10.3));
        _zoneRepo.Zones.Add(_zoneNorth);
        _zoneRepo.Zones.Add(_foreignZone);

        _row1 = PlantingRow.Create(_zoneNorth.Id, "Row 1", CreateLineString(106.01, 10.01, 106.09, 10.09));
        AttachRowZone(_row1, _zoneNorth);
        _rowRepo.PlantingRows.Add(_row1);

        var position1 = PlantPosition.Create(_row1.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.05, 10.05)));
        var varietyId = Guid.NewGuid();
        _plant1 = Plant.Create(position1.Id, varietyId, TodayInVietnam.AddDays(-30), TodayInVietnam).Value;
        AttachPlantHierarchy(_plant1, position1, _row1, _zoneNorth);
        _plantRepo.Plants.Add(_plant1);

        var ownedLifecycle = VarietyLifecycle.Create(_primaryOrchard.Id, varietyId, TodayInVietnam.AddDays(-10), 1).Value;
        var ownedLStage = ownedLifecycle.AddLifecycleStage(1, "Vegetative").Value;
        var ownedSStage = ownedLStage.AddSeasonalStage(1, "Leaf Flush").Value;
        _ownedCareAction = ownedSStage.AddCareAction("Canopy Inspection", CareActionRecurrence.Recurring, 7, null).Value;
        AttachCareActionSeasonalStage(_ownedCareAction, ownedSStage);
        _careActionRepo.CareActions.Add(_ownedCareAction);

        var foreignLifecycle = VarietyLifecycle.CreatePublished(
            varietyId, "VG-MANGO-DESIGNATED", "Designated Mango Protocol", TodayInVietnam.AddDays(-10), TodayInVietnam,
            Guid.NewGuid(), "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", FixedUtcNow,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var foreignLStage = foreignLifecycle.AddLifecycleStage(1, "Vegetative").Value;
        var foreignSStage = foreignLStage.AddSeasonalStage(1, "Leaf Flush").Value;
        _foreignCareAction = foreignSStage.AddCareAction("Foreign Inspection", CareActionRecurrence.Recurring, 7, null).Value;
        AttachCareActionSeasonalStage(_foreignCareAction, foreignSStage);
        _careActionRepo.CareActions.Add(_foreignCareAction);

        var brokenSStage = ownedLStage.AddSeasonalStage(2, "Flowering").Value;
        _missingStageCareAction = brokenSStage.AddCareAction("Broken Graph Action", CareActionRecurrence.Recurring, 14, null).Value;
        AttachCareActionSeasonalStage(_missingStageCareAction, null);
        _careActionRepo.CareActions.Add(_missingStageCareAction);
    }

    [Test]
    public async Task UT_INS_010_CreateInspection_ZoneTargetWithOwnedCareAction_ReturnsSuccessAndPersistsEntity()
    {
        var handler = CreateCreateHandler();
        var command = new CreateInspectionCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            _ownedCareAction.Id,
            nameof(InspectionOutcome.NoAbnormality),
            "Routine zone inspection");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(result.Value.MemberOrchardId, Is.EqualTo(_primaryOrchard.Id));
            Assert.That(result.Value.InspectionDate, Is.EqualTo(TodayInVietnam));
            Assert.That(result.Value.Scope, Is.EqualTo(InspectionScope.Zone));
            Assert.That(result.Value.TargetZoneId, Is.EqualTo(_zoneNorth.Id));
            Assert.That(result.Value.TargetRowId, Is.Null);
            Assert.That(result.Value.TargetPlantId, Is.Null);
            Assert.That(result.Value.PlannedCareActionId, Is.EqualTo(_ownedCareAction.Id));
            Assert.That(result.Value.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(result.Value.Notes, Is.EqualTo("Routine zone inspection"));
            Assert.That(_inspectionRepo.AddCallCount, Is.EqualTo(1));
            Assert.That(_inspectionRepo.Inspections, Has.Count.EqualTo(1));
            Assert.That(_inspectionRepo.Inspections[0].Id, Is.EqualTo(result.Value.Id));
            Assert.That(_inspectionRepo.Inspections[0].PlannedCareActionId, Is.EqualTo(_ownedCareAction.Id));
            Assert.That(_timeProvider.ReadCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_INS_011_CreateInspection_RowAndPlantScopes_PreserveTargetsAndOutcomes()
    {
        var handler = CreateCreateHandler();

        var rowCommand = new CreateInspectionCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Row),
            null,
            _row1.Id,
            null,
            null,
            nameof(InspectionOutcome.AbnormalityFound),
            "Row yellowing");

        var plantCommand = new CreateInspectionCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Plant),
            null,
            null,
            _plant1.Id,
            null,
            nameof(InspectionOutcome.NoAbnormality),
            "Plant healthy");

        var rowResult = await handler.Handle(rowCommand, CancellationToken.None);
        var plantResult = await handler.Handle(plantCommand, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rowResult.IsSuccess, Is.True);
            Assert.That(rowResult.Value.Scope, Is.EqualTo(InspectionScope.Row));
            Assert.That(rowResult.Value.TargetZoneId, Is.Null);
            Assert.That(rowResult.Value.TargetRowId, Is.EqualTo(_row1.Id));
            Assert.That(rowResult.Value.TargetPlantId, Is.Null);
            Assert.That(rowResult.Value.Result, Is.EqualTo(InspectionOutcome.AbnormalityFound));

            Assert.That(plantResult.IsSuccess, Is.True);
            Assert.That(plantResult.Value.Scope, Is.EqualTo(InspectionScope.Plant));
            Assert.That(plantResult.Value.TargetZoneId, Is.Null);
            Assert.That(plantResult.Value.TargetRowId, Is.Null);
            Assert.That(plantResult.Value.TargetPlantId, Is.EqualTo(_plant1.Id));
            Assert.That(plantResult.Value.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(_inspectionRepo.AddCallCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task UT_INS_012_CreateInspection_DateBoundaries_EnforceRequiredAndPreDbFutureGuard()
    {
        var validator = new CreateInspectionCommandValidator();
        var handler = CreateCreateHandler();

        var missingDateCmd = new CreateInspectionCommand(
            _primaryOrchard.Id,
            null,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            nameof(InspectionOutcome.NoAbnormality),
            null);

        var futureDateCmd = missingDateCmd with { InspectionDate = TodayInVietnam.AddDays(1) };
        var todayDateCmd = missingDateCmd with { InspectionDate = TodayInVietnam };
        var pastDateCmd = missingDateCmd with { InspectionDate = new DateOnly(2026, 11, 1) };

        var missingDateValidation = await validator.ValidateAsync(missingDateCmd);
        var todayValidation = await validator.ValidateAsync(todayDateCmd);
        var pastValidation = await validator.ValidateAsync(pastDateCmd);

        // SPEC §10.2 keeps Inspection.FutureDateNotAllowed as a 2-segment business root error evaluated pre-DB before orchard ownership.
        var futureHandlerResult = await handler.Handle(futureDateCmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingDateValidation.IsValid, Is.False);
            Assert.That(
                missingDateValidation.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.DateRequired),
                Is.True);

            Assert.That(futureHandlerResult.IsFailure, Is.True);
            Assert.That(futureHandlerResult.Error.Code, Is.EqualTo(InspectionResultErrors.FutureDateNotAllowed.Code));
            Assert.That(_orchardRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(_zoneRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(_rowRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(_plantRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(_careActionRepo.GetCallCount, Is.EqualTo(0));
            Assert.That(_inspectionRepo.AddCallCount, Is.EqualTo(0));

            Assert.That(todayValidation.IsValid, Is.True);
            Assert.That(pastValidation.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_INS_013_CreateInspectionValidator_TargetExclusivityEnumsGuidsAndNotesTrimBounds()
    {
        var validator = new CreateInspectionCommandValidator();
        var baseCmd = new CreateInspectionCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            nameof(InspectionOutcome.NoAbnormality),
            null);

        var multiTarget = await validator.ValidateAsync(baseCmd with { TargetRowId = _row1.Id });
        var zeroTarget = await validator.ValidateAsync(baseCmd with { TargetZoneId = null });
        var nullScope = await validator.ValidateAsync(baseCmd with { Scope = null });
        var invalidScope = await validator.ValidateAsync(baseCmd with { Scope = "InvalidScope" });
        var lowercaseScope = await validator.ValidateAsync(baseCmd with { Scope = "zone" });
        var paddedScope = await validator.ValidateAsync(baseCmd with { Scope = " Zone " });
        var nullResult = await validator.ValidateAsync(baseCmd with { Result = null });
        var invalidResult = await validator.ValidateAsync(baseCmd with { Result = "BadResult" });
        var emptyTargetZoneId = await validator.ValidateAsync(baseCmd with { TargetZoneId = Guid.Empty });
        var emptyTargetRowId = await validator.ValidateAsync(baseCmd with
        {
            Scope = nameof(InspectionScope.Row),
            TargetZoneId = null,
            TargetRowId = Guid.Empty
        });
        var emptyTargetPlantId = await validator.ValidateAsync(baseCmd with
        {
            Scope = nameof(InspectionScope.Plant),
            TargetZoneId = null,
            TargetPlantId = Guid.Empty
        });
        var emptyPlannedActionId = await validator.ValidateAsync(baseCmd with { PlannedCareActionId = Guid.Empty });
        var notesTooLong = await validator.ValidateAsync(baseCmd with { Notes = new string('a', 1001) });
        var notesExactTrimmed = await validator.ValidateAsync(baseCmd with { Notes = $"  {new string('a', 1000)}  " });

        Assert.Multiple(() =>
        {
            Assert.That(multiTarget.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.TargetScopeInvalidTarget), Is.True);
            Assert.That(zeroTarget.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.TargetScopeInvalidTarget), Is.True);
            Assert.That(nullScope.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ScopeRequired), Is.True);
            Assert.That(invalidScope.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ScopeInvalid), Is.True);
            Assert.That(lowercaseScope.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ScopeInvalid), Is.True);
            Assert.That(paddedScope.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ScopeInvalid), Is.True);
            Assert.That(nullResult.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ResultRequired), Is.True);
            Assert.That(invalidResult.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.ResultInvalid), Is.True);
            Assert.That(emptyTargetZoneId.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.TargetZoneIdInvalid), Is.True);
            Assert.That(emptyTargetRowId.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.TargetRowIdInvalid), Is.True);
            Assert.That(emptyTargetPlantId.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.TargetPlantIdInvalid), Is.True);
            Assert.That(emptyPlannedActionId.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.PlannedCareActionIdInvalid), Is.True);
            Assert.That(notesTooLong.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.NotesTooLong), Is.True);
            Assert.That(notesExactTrimmed.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_INS_014_CreateInspection_ForeignOrBrokenReferences_Return404MaskedErrors()
    {
        var handler = CreateCreateHandler();
        var baseCmd = new CreateInspectionCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            nameof(InspectionOutcome.NoAbnormality),
            null);

        var foreignZoneResult = await handler.Handle(baseCmd with { TargetZoneId = _foreignZone.Id }, CancellationToken.None);
        var foreignActionResult = await handler.Handle(baseCmd with { PlannedCareActionId = _foreignCareAction.Id }, CancellationToken.None);
        var brokenGraphActionResult = await handler.Handle(baseCmd with { PlannedCareActionId = _missingStageCareAction.Id }, CancellationToken.None);
        var missingZoneResult = await handler.Handle(baseCmd with { TargetZoneId = Guid.NewGuid() }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignZoneResult.IsFailure, Is.True);
            Assert.That(foreignZoneResult.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));

            Assert.That(foreignActionResult.IsFailure, Is.True);
            Assert.That(foreignActionResult.Error.Code, Is.EqualTo("CareAction.NotFound"));

            Assert.That(brokenGraphActionResult.IsFailure, Is.True);
            Assert.That(brokenGraphActionResult.Error.Code, Is.EqualTo("CareAction.NotFound"));

            Assert.That(missingZoneResult.IsFailure, Is.True);
            Assert.That(missingZoneResult.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));

            Assert.That(_inspectionRepo.AddCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_INS_015_GetInspectionsPaged_WithFilters_ReturnsPageAndForwardsParameters()
    {
        for (var i = 0; i < 15; i++)
        {
            _inspectionQueries.Items.Add(new InspectionSummaryResponse
            {
                Id = Guid.NewGuid(),
                InspectionDate = TodayInVietnam.AddDays(-i),
                Scope = InspectionScope.Zone,
                TargetZoneId = _zoneNorth.Id,
                TargetDisplayName = "Zone North",
                Result = InspectionOutcome.NoAbnormality,
                HasPlannedCareAction = false,
                NotesSnippet = $"Inspection {i}",
                CreatedAt = FixedUtcNow.AddMinutes(-i)
            });
        }

        var handler = new GetInspectionsPagedQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _inspectionQueries, _currentUser);
        var query = new GetInspectionsPagedQuery(
            _primaryOrchard.Id,
            1,
            10,
            nameof(InspectionScope.Zone),
            nameof(InspectionOutcome.NoAbnormality),
            new DateOnly(2026, 11, 1),
            TodayInVietnam);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Items, Has.Count.EqualTo(10));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(15));
            Assert.That(result.Value.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(result.Value.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(result.Value.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(result.Value.Metadata.HasPreviousPage, Is.False);
            Assert.That(result.Value.Metadata.HasNextPage, Is.True);

            Assert.That(_inspectionQueries.LastOrchardId, Is.EqualTo(_primaryOrchard.Id));
            Assert.That(_inspectionQueries.LastPageNumber, Is.EqualTo(1));
            Assert.That(_inspectionQueries.LastPageSize, Is.EqualTo(10));
            Assert.That(_inspectionQueries.LastScope, Is.EqualTo(InspectionScope.Zone));
            Assert.That(_inspectionQueries.LastResult, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(_inspectionQueries.LastFromDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
            Assert.That(_inspectionQueries.LastToDate, Is.EqualTo(TodayInVietnam));
        });
    }

    [Test]
    public async Task UT_INS_016_GetInspectionsPagedValidator_PagingBoundsOverflowAndInvertedDateRange()
    {
        var validator = new GetInspectionsPagedQueryValidator();
        var baseQuery = new GetInspectionsPagedQuery(_primaryOrchard.Id);

        var pageZero = await validator.ValidateAsync(baseQuery with { PageNumber = 0 });
        var pageNegative = await validator.ValidateAsync(baseQuery with { PageNumber = -1 });
        var sizeZero = await validator.ValidateAsync(baseQuery with { PageSize = 0 });
        var sizeTooLarge = await validator.ValidateAsync(baseQuery with { PageSize = 101 });
        var offsetOverflow = await validator.ValidateAsync(baseQuery with { PageNumber = int.MaxValue, PageSize = 2 });
        var invertedDates = await validator.ValidateAsync(baseQuery with
        {
            FromDate = new DateOnly(2026, 11, 20),
            ToDate = new DateOnly(2026, 11, 19)
        });

        Assert.Multiple(() =>
        {
            Assert.That(pageZero.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageNumberOutOfRange), Is.True);
            Assert.That(pageNegative.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageNumberOutOfRange), Is.True);
            Assert.That(sizeZero.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageSizeOutOfRange), Is.True);
            Assert.That(sizeTooLarge.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageSizeOutOfRange), Is.True);
            Assert.That(offsetOverflow.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageNumberOutOfRange), Is.True);
            Assert.That(invertedDates.Errors.Any(e => e.ErrorCode == InspectionValidationCodes.DateRangeInvalid), Is.True);
        });
    }

    [Test]
    public async Task UT_INS_017_GetInspectionById_OwnedInspection_ReturnsHydratedDetailDto()
    {
        var inspectionId = Guid.NewGuid();
        var detail = new InspectionDetailResponse
        {
            Id = inspectionId,
            MemberOrchardId = _primaryOrchard.Id,
            InspectionDate = TodayInVietnam,
            Scope = InspectionScope.Zone,
            TargetZoneId = _zoneNorth.Id,
            AncestorZoneName = "Zone North",
            PlannedCareActionId = _ownedCareAction.Id,
            Result = InspectionOutcome.NoAbnormality,
            Notes = "Hydrated note",
            CreatedAt = FixedUtcNow
        };
        _inspectionQueries.Details[(_primaryOrchard.Id, inspectionId)] = detail;

        var handler = new GetInspectionByIdQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _inspectionQueries, _currentUser);
        var result = await handler.Handle(new GetInspectionByIdQuery(_primaryOrchard.Id, inspectionId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(inspectionId));
            Assert.That(result.Value.MemberOrchardId, Is.EqualTo(_primaryOrchard.Id));
            Assert.That(result.Value.AncestorZoneName, Is.EqualTo("Zone North"));
            Assert.That(result.Value.Notes, Is.EqualTo("Hydrated note"));
            Assert.That(_inspectionQueries.GetByIdCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_INS_018_GetInspectionById_MissingOrForeignInspection_ReturnsInspectionNotFound()
    {
        var handler = new GetInspectionByIdQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _inspectionQueries, _currentUser);
        var result = await handler.Handle(new GetInspectionByIdQuery(_primaryOrchard.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InspectionResultErrors.NotFoundCode));
        });
    }

    private CreateInspectionCommandHandler CreateCreateHandler() =>
        new(
            _orchardRepo,
            _zoneRepo,
            _rowRepo,
            _plantRepo,
            _careActionRepo,
            _inspectionRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static void AttachRowZone(PlantingRow row, Zone zone) =>
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(row, zone);

    private static void AttachPlantHierarchy(Plant plant, PlantPosition position, PlantingRow row, Zone zone)
    {
        AttachRowZone(row, zone);
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(position, row);
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(plant, position);
    }

    private static void AttachCareActionSeasonalStage(CareAction action, SeasonalStage? seasonalStage) =>
        typeof(CareAction).GetProperty(nameof(CareAction.SeasonalStage), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(action, seasonalStage);

    private sealed class TrackingMemberOrchardRepository : IMemberOrchardRepository
    {
        private readonly FakeMemberOrchardRepository _inner = new();

        public List<MemberOrchard> Orchards => _inner.Orchards;
        public int GetByIdCallCount { get; private set; }

        public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            return _inner.GetByIdAsync(id, ct);
        }

        public Task<MemberOrchard?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            _inner.GetForUpdateAsync(id, originalRowVersion, ct);

        public Task<bool> HasConflictingBoundaryAsync(
            Guid excludedOrchardId, NetTopologySuite.Geometries.Polygon candidateBoundary, CancellationToken ct = default) =>
            _inner.HasConflictingBoundaryAsync(excludedOrchardId, candidateBoundary, ct);

        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion) =>
            _inner.SetOriginalRowVersion(orchard, rowVersion);

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default) =>
            _inner.GetByPlantIdAsync(plantId, ct);

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            _inner.GetByPlantPositionIdAsync(plantPositionId, ct);

        public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default) =>
            _inner.GetByOwnerIdAsync(ownerId, ct);

        public Task AddAsync(MemberOrchard orchard, CancellationToken ct = default) =>
            _inner.AddAsync(orchard, ct);
    }

    private sealed class TrackingZoneRepository : IZoneRepository
    {
        private readonly FakeZoneRepository _inner = new();

        public List<Zone> Zones => _inner.Zones;
        public int GetByIdCallCount { get; private set; }

        public Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            return _inner.GetByIdAsync(id, ct);
        }

        public Task<Zone?> GetByIdWithoutRowsAsync(Guid id, CancellationToken ct = default) =>
            _inner.GetByIdWithoutRowsAsync(id, ct);

        public Task<int?> GetVertexCountByIdAsync(Guid zoneId, Guid? memberOrchardId = null, CancellationToken ct = default) =>
            _inner.GetVertexCountByIdAsync(zoneId, memberOrchardId, ct);

        public Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default) =>
            _inner.GetByMemberOrchardIdAsync(memberOrchardId, ct);

        public Task<bool> HasAssociatedHistoryAsync(Guid zoneId, CancellationToken ct = default) =>
            _inner.HasAssociatedHistoryAsync(zoneId, ct);

        public void Remove(Zone zone) =>
            _inner.Remove(zone);

        public void SetOriginalRowVersion(Zone zone, byte[] rowVersion) =>
            _inner.SetOriginalRowVersion(zone, rowVersion);

        public Task AddAsync(Zone zone, CancellationToken ct = default) =>
            _inner.AddAsync(zone, ct);
    }

    private sealed class TrackingPlantingRowRepository : IPlantingRowRepository
    {
        private readonly FakePlantingRowRepository _inner = new();

        public List<PlantingRow> PlantingRows => _inner.PlantingRows;
        public int GetByIdCallCount { get; private set; }

        public Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            return _inner.GetByIdAsync(id, ct);
        }

        public Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default) =>
            _inner.ExistsInZoneAsync(plantingRowId, zoneId, ct);

        public Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default) =>
            _inner.GetVertexCountByIdAsync(plantingRowId, zoneId, ct);

        public Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default) =>
            _inner.GetByZoneIdAsync(zoneId, ct);

        public Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default) =>
            _inner.HasAssociatedHistoryAsync(plantingRowId, ct);

        public void Remove(PlantingRow plantingRow) =>
            _inner.Remove(plantingRow);

        public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion) =>
            _inner.SetOriginalRowVersion(plantingRow, rowVersion);

        public Task AddAsync(PlantingRow plantingRow, CancellationToken ct = default) =>
            _inner.AddAsync(plantingRow, ct);
    }

    private sealed class TrackingPlantRepository : IPlantRepository
    {
        private readonly FakePlantRepository _inner = new();

        public List<Plant> Plants => _inner.Plants;
        public int GetByIdCallCount { get; private set; }

        public Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            return _inner.GetByIdAsync(id, ct);
        }

        public Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
            _inner.GetByIdsWithHierarchyAsync(ids, ct);

        public Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            _inner.GetActiveByPositionIdAsync(plantPositionId, ct);

        public Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            _inner.GetHistoryByPositionIdAsync(plantPositionId, ct);

        public Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            _inner.GetLatestByPositionIdAsync(plantPositionId, ct);

        public Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default) =>
            _inner.HasPlantsOnRowAsync(rowId, ct);

        public Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default) =>
            _inner.HasActivePlantsOnRowAsync(rowId, ct);

        public Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            _inner.HasAnyPlantByPositionIdAsync(plantPositionId, ct);

        public Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default) =>
            _inner.GetPositionIdsWithPlantsByRowIdAsync(rowId, ct);

        public Task AddAsync(Plant plant, CancellationToken ct = default) =>
            _inner.AddAsync(plant, ct);

        public void SetOriginalRowVersion(Plant plant, byte[] rowVersion) =>
            _inner.SetOriginalRowVersion(plant, rowVersion);
    }

    private sealed class FakeCareActionRepository : ICareActionRepository
    {
        public List<CareAction> CareActions { get; } = [];
        public int GetCallCount { get; private set; }

        public Task<CareAction?> GetByIdWithOwnershipGraphAsync(Guid id, CancellationToken ct = default)
        {
            GetCallCount++;
            return Task.FromResult(CareActions.FirstOrDefault(c => c.Id == id));
        }
    }

    private sealed class FakeInspectionResultRepository : IInspectionResultRepository
    {
        public List<InspectionResult> Inspections { get; } = [];
        public int AddCallCount { get; private set; }

        public Task<InspectionResult?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Inspections.FirstOrDefault(i => i.Id == id));

        public Task AddAsync(InspectionResult inspectionResult, CancellationToken ct = default)
        {
            AddCallCount++;
            Inspections.Add(inspectionResult);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeInspectionQueries : IInspectionQueries
    {
        public List<InspectionSummaryResponse> Items { get; } = [];
        public Dictionary<(Guid OrchardId, Guid InspectionId), InspectionDetailResponse> Details { get; } = [];

        public Guid LastOrchardId { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public InspectionScope? LastScope { get; private set; }
        public InspectionOutcome? LastResult { get; private set; }
        public DateOnly? LastFromDate { get; private set; }
        public DateOnly? LastToDate { get; private set; }
        public int GetByIdCallCount { get; private set; }

        public Task<PaginatedList<InspectionSummaryResponse>> GetPagedAsync(
            Guid orchardId,
            int pageNumber,
            int pageSize,
            InspectionScope? scope,
            InspectionOutcome? result,
            DateOnly? fromDate,
            DateOnly? toDate,
            CancellationToken ct = default)
        {
            LastOrchardId = orchardId;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            LastScope = scope;
            LastResult = result;
            LastFromDate = fromDate;
            LastToDate = toDate;

            var pageItems = Items.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new PaginatedList<InspectionSummaryResponse>(pageItems, Items.Count, pageNumber, pageSize));
        }

        public Task<InspectionDetailResponse?> GetByIdAsync(
            Guid orchardId,
            Guid inspectionId,
            CancellationToken ct = default)
        {
            GetByIdCallCount++;
            return Task.FromResult(Details.TryGetValue((orchardId, inspectionId), out var dto) ? dto : null);
        }
    }
}
