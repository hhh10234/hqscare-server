using System.Reflection;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.Findings.Commands.CreateFinding;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Findings.Queries.GetFindingById;
using HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.UnitTests.Features.Findings;

[TestFixture]
public sealed class CreateAndQueryFindingTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly TodayInVietnam = new(2026, 11, 23);
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    private Guid _ownerAId;
    private Guid _ownerBId;
    private MemberOrchard _primaryOrchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zoneNorth = null!;
    private Zone _foreignZone = null!;
    private PlantingRow _row1 = null!;
    private Plant _plant1 = null!;
    private InspectionResult _ownedInspection = null!;
    private InspectionResult _foreignInspection = null!;

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeZoneRepository _zoneRepo = null!;
    private FakePlantingRowRepository _rowRepo = null!;
    private FakePlantRepository _plantRepo = null!;
    private FakeInspectionResultRepository _inspectionRepo = null!;
    private FakeFindingRepository _findingRepo = null!;
    private FakeFindingQueries _findingQueries = null!;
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
        _zoneRepo = new FakeZoneRepository();
        _rowRepo = new FakePlantingRowRepository();
        _plantRepo = new FakePlantRepository();
        _inspectionRepo = new FakeInspectionResultRepository();
        _findingRepo = new FakeFindingRepository();
        _findingQueries = new FakeFindingQueries();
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
        _plant1 = Plant.Create(position1.Id, Guid.NewGuid(), TodayInVietnam.AddDays(-30), TodayInVietnam).Value;
        AttachPlantHierarchy(_plant1, position1, _row1, _zoneNorth);
        _plantRepo.Plants.Add(_plant1);

        _ownedInspection = InspectionResult.Create(
            _primaryOrchard.Id,
            TodayInVietnam,
            InspectionScope.Zone,
            InspectionOutcome.AbnormalityFound,
            TodayInVietnam,
            targetZoneId: _zoneNorth.Id,
            targetZone: _zoneNorth).Value;
        _inspectionRepo.Inspections.Add(_ownedInspection);

        _foreignInspection = InspectionResult.Create(
            _foreignOrchard.Id,
            TodayInVietnam,
            InspectionScope.Zone,
            InspectionOutcome.AbnormalityFound,
            TodayInVietnam,
            targetZoneId: _foreignZone.Id,
            targetZone: _foreignZone).Value;
        _inspectionRepo.Inspections.Add(_foreignInspection);
    }

    [Test]
    public async Task UT_FND_010_CreateFinding_ZoneWithOwnedInspection_ReturnsOpenMonitoringAndRowVersion()
    {
        var handler = CreateCreateHandler();
        var command = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            _ownedInspection.Id,
            "Leaf yellowing in zone",
            "Monitored closely");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var decodedToken = Convert.FromBase64String(result.Value.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(result.Value.MemberOrchardId, Is.EqualTo(_primaryOrchard.Id));
            Assert.That(result.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(result.Value.InspectionResultId, Is.EqualTo(_ownedInspection.Id));
            Assert.That(result.Value.AffectedScope, Is.EqualTo(InspectionScope.Zone));
            Assert.That(result.Value.AffectedZoneId, Is.EqualTo(_zoneNorth.Id));
            Assert.That(result.Value.Description, Is.EqualTo("Leaf yellowing in zone"));
            Assert.That(result.Value.Notes, Is.EqualTo("Monitored closely"));
            Assert.That(decodedToken, Has.Length.EqualTo(8));
            Assert.That(_findingRepo.AddCallCount, Is.EqualTo(1));
            Assert.That(_findingRepo.Findings[0].Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(_findingRepo.Findings[0].InspectionResultId, Is.EqualTo(_ownedInspection.Id));
        });
    }

    [Test]
    public async Task UT_FND_011_CreateFinding_RowAndPlantScopes_PreserveAffectedTargetsAndOpenMonitoring()
    {
        var handler = CreateCreateHandler();

        var rowCommand = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Row),
            null,
            _row1.Id,
            null,
            null,
            "Row mildew spots",
            null);

        var plantCommand = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Plant),
            null,
            null,
            _plant1.Id,
            null,
            "Branch borer detected",
            null);

        var rowResult = await handler.Handle(rowCommand, CancellationToken.None);
        var plantResult = await handler.Handle(plantCommand, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rowResult.IsSuccess, Is.True);
            Assert.That(rowResult.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(rowResult.Value.AffectedScope, Is.EqualTo(InspectionScope.Row));
            Assert.That(rowResult.Value.AffectedRowId, Is.EqualTo(_row1.Id));
            Assert.That(rowResult.Value.AffectedZoneId, Is.Null);
            Assert.That(rowResult.Value.AffectedPlantId, Is.Null);

            Assert.That(plantResult.IsSuccess, Is.True);
            Assert.That(plantResult.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(plantResult.Value.AffectedScope, Is.EqualTo(InspectionScope.Plant));
            Assert.That(plantResult.Value.AffectedPlantId, Is.EqualTo(_plant1.Id));
            Assert.That(plantResult.Value.AffectedZoneId, Is.Null);
            Assert.That(plantResult.Value.AffectedRowId, Is.Null);
        });
    }

    [Test]
    public async Task UT_FND_012_CreateFindingValidator_TargetExclusivityScopeEnumsAndEmptyGuid()
    {
        var validator = new CreateFindingCommandValidator(_timeProvider);
        var baseCmd = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            "Spot observation",
            null);

        var multiTarget = await validator.ValidateAsync(baseCmd with { AffectedRowId = _row1.Id });
        var zeroTarget = await validator.ValidateAsync(baseCmd with { AffectedZoneId = null });
        var nullScope = await validator.ValidateAsync(baseCmd with { AffectedScope = null });
        var badScope = await validator.ValidateAsync(baseCmd with { AffectedScope = "BadScope" });
        var emptyZoneId = await validator.ValidateAsync(baseCmd with { AffectedZoneId = Guid.Empty });

        Assert.Multiple(() =>
        {
            Assert.That(multiTarget.Errors.Any(e => e.ErrorCode == FindingValidationCodes.AffectedScopeInvalidTarget), Is.True);
            Assert.That(zeroTarget.Errors.Any(e => e.ErrorCode == FindingValidationCodes.AffectedScopeInvalidTarget), Is.True);
            Assert.That(nullScope.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ScopeRequired), Is.True);
            Assert.That(badScope.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ScopeInvalid), Is.True);
            Assert.That(emptyZoneId.Errors.Any(e => e.ErrorCode == FindingValidationCodes.AffectedZoneIdInvalid), Is.True);
        });
    }

    [Test]
    public async Task UT_FND_013_CreateFindingValidator_DateDescriptionNotesBoundsAndNoTitleProperty()
    {
        var validator = new CreateFindingCommandValidator(_timeProvider);
        var baseCmd = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            "Valid description",
            null);

        var missingDate = await validator.ValidateAsync(baseCmd with { RecordedDate = null });
        var futureDate = await validator.ValidateAsync(baseCmd with { RecordedDate = TodayInVietnam.AddDays(1) });
        var nullDesc = await validator.ValidateAsync(baseCmd with { Description = null });
        var blankDesc = await validator.ValidateAsync(baseCmd with { Description = "   " });
        var tooLongDesc = await validator.ValidateAsync(baseCmd with { Description = new string('x', 1001) });
        var exactTrimmedDesc = await validator.ValidateAsync(baseCmd with { Description = $"  {new string('x', 1000)}  " });
        var tooLongNotes = await validator.ValidateAsync(baseCmd with { Notes = new string('n', 1001) });
        var titleProp = typeof(CreateFindingCommand).GetProperty("Title", BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

        Assert.Multiple(() =>
        {
            Assert.That(missingDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RecordedDateRequired), Is.True);
            Assert.That(futureDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RecordedDateFutureDateNotAllowed), Is.True);
            Assert.That(nullDesc.Errors.Any(e => e.ErrorCode == FindingValidationCodes.DescriptionRequired), Is.True);
            Assert.That(blankDesc.Errors.Any(e => e.ErrorCode == FindingValidationCodes.DescriptionRequired), Is.True);
            Assert.That(tooLongDesc.Errors.Any(e => e.ErrorCode == FindingValidationCodes.DescriptionTooLong), Is.True);
            Assert.That(exactTrimmedDesc.IsValid, Is.True);
            Assert.That(tooLongNotes.Errors.Any(e => e.ErrorCode == FindingValidationCodes.NotesTooLong), Is.True);
            Assert.That(titleProp, Is.Null);
        });
    }

    [Test]
    public async Task UT_FND_014_CreateFinding_ForeignReferencesEmptyInspectionGuidAndNullInspection()
    {
        var validator = new CreateFindingCommandValidator(_timeProvider);
        var handler = CreateCreateHandler();
        var baseCmd = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Zone),
            _zoneNorth.Id,
            null,
            null,
            null,
            "Valid finding description",
            null);

        var emptyInspectionValidation = await validator.ValidateAsync(baseCmd with { InspectionResultId = Guid.Empty });
        var foreignInspectionResult = await handler.Handle(baseCmd with { InspectionResultId = _foreignInspection.Id }, CancellationToken.None);
        var foreignZoneResult = await handler.Handle(baseCmd with { AffectedZoneId = _foreignZone.Id }, CancellationToken.None);
        var nullInspectionResult = await handler.Handle(baseCmd with { InspectionResultId = null }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(
                emptyInspectionValidation.Errors.Any(e => e.ErrorCode == FindingValidationCodes.InspectionResultIdInvalid),
                Is.True);

            Assert.That(foreignInspectionResult.IsFailure, Is.True);
            Assert.That(foreignInspectionResult.Error.Code, Is.EqualTo(InspectionResultErrors.NotFoundCode));

            Assert.That(foreignZoneResult.IsFailure, Is.True);
            Assert.That(foreignZoneResult.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));

            Assert.That(nullInspectionResult.IsSuccess, Is.True);
            Assert.That(nullInspectionResult.Value.InspectionResultId, Is.Null);
        });
    }

    [Test]
    public async Task UT_FND_015_CreateFinding_OnActivePlant_PreservesPlantBiologicalLifecycleStatus()
    {
        var handler = CreateCreateHandler();
        var initialStatus = _plant1.LifecycleStatus;
        var initialEffectiveDate = _plant1.StatusEffectiveDate;

        var command = new CreateFindingCommand(
            _primaryOrchard.Id,
            TodayInVietnam,
            nameof(InspectionScope.Plant),
            null,
            null,
            _plant1.Id,
            null,
            "Scale insects on stem",
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_plant1.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(_plant1.LifecycleStatus, Is.EqualTo(initialStatus));
            Assert.That(_plant1.StatusEffectiveDate, Is.EqualTo(initialEffectiveDate));
        });
    }

    [Test]
    public async Task UT_FND_016_GetFindingsPaged_IsUnresolvedTrue_ReturnsOnlyOpenMonitoringAndUnderTreatment()
    {
        _findingQueries.Items.Add(CreateSummary(FindingStatus.OpenMonitoring));
        _findingQueries.Items.Add(CreateSummary(FindingStatus.UnderTreatment));
        _findingQueries.Items.Add(CreateSummary(FindingStatus.Resolved, TodayInVietnam));

        var handler = new GetFindingsPagedQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _findingQueries, _currentUser);

        var unresolvedResult = await handler.Handle(
            new GetFindingsPagedQuery(_primaryOrchard.Id, 1, 20, null, IsUnresolved: true),
            CancellationToken.None);

        var multiStatusResult = await handler.Handle(
            new GetFindingsPagedQuery(_primaryOrchard.Id, 1, 20, "OpenMonitoring,UnderTreatment"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(unresolvedResult.IsSuccess, Is.True);
            Assert.That(unresolvedResult.Value.Items, Has.Count.EqualTo(2));
            Assert.That(unresolvedResult.Value.Items.All(i => i.Status != FindingStatus.Resolved), Is.True);

            Assert.That(multiStatusResult.IsSuccess, Is.True);
            Assert.That(multiStatusResult.Value.Items, Has.Count.EqualTo(2));
            Assert.That(multiStatusResult.Value.Items.All(i => i.Status != FindingStatus.Resolved), Is.True);
        });
    }

    [Test]
    public async Task UT_FND_017_GetFindingsPagedValidator_PagingOverflowConflictingFilterAndDateRange()
    {
        var validator = new GetFindingsPagedQueryValidator();
        var baseQuery = new GetFindingsPagedQuery(_primaryOrchard.Id);

        var pageZero = await validator.ValidateAsync(baseQuery with { PageNumber = 0 });
        var sizeTooLarge = await validator.ValidateAsync(baseQuery with { PageSize = 101 });
        var conflictingFilter = await validator.ValidateAsync(baseQuery with
        {
            IsUnresolved = true,
            Status = nameof(FindingStatus.Resolved)
        });
        var offsetOverflow = await validator.ValidateAsync(baseQuery with
        {
            PageNumber = int.MaxValue,
            PageSize = 100
        });
        var invertedDates = await validator.ValidateAsync(baseQuery with
        {
            FromDate = TodayInVietnam,
            ToDate = new DateOnly(2026, 11, 20)
        });

        Assert.Multiple(() =>
        {
            Assert.That(pageZero.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageNumberOutOfRange), Is.True);
            Assert.That(sizeTooLarge.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageSizeOutOfRange), Is.True);
            Assert.That(conflictingFilter.Errors.Any(e => e.ErrorCode == FindingValidationCodes.StatusFilterConflicting), Is.True);
            Assert.That(offsetOverflow.Errors.Any(e => e.ErrorCode == CommonValidationCodes.PageNumberOutOfRange), Is.True);
            Assert.That(invertedDates.Errors.Any(e => e.ErrorCode == FindingValidationCodes.DateRangeInvalid), Is.True);
        });
    }

    [Test]
    public async Task UT_FND_018_GetFindingById_CapsObservationsAt50AndTasksAt20AndPreservesFullText()
    {
        var findingId = Guid.NewGuid();
        var fullDescription = new string('D', 800);
        var fullNotes = new string('N', 600);

        var top50Observations = Enumerable.Range(0, 50)
            .Select(i => new ObservationItem
            {
                Id = Guid.NewGuid(),
                ObservationDate = TodayInVietnam.AddDays(-i),
                Observation = $"Obs {i}"
            })
            .ToArray();

        var top20Tasks = Enumerable.Range(0, 20)
            .Select(i => new LinkedTaskItem
            {
                TaskId = Guid.NewGuid(),
                ChosenTreatment = $"Treatment {i}",
                Status = CareTaskStatus.Scheduled,
                ExecutionDate = TodayInVietnam.AddDays(20 - i)
            })
            .ToArray();

        _findingQueries.Details[( _primaryOrchard.Id, findingId )] = new FindingDetailResponse
        {
            Id = findingId,
            MemberOrchardId = _primaryOrchard.Id,
            AffectedScope = InspectionScope.Zone,
            AffectedZoneId = _zoneNorth.Id,
            Description = fullDescription,
            Notes = fullNotes,
            Status = FindingStatus.UnderTreatment,
            RecordedDate = TodayInVietnam.AddDays(-5),
            RowVersion = Convert.ToBase64String(DefaultRowVersion),
            TotalObservationCount = 60,
            IsObservationListTruncated = true,
            Observations = top50Observations,
            TotalCorrectiveTaskCount = 25,
            IsCorrectiveTaskListTruncated = true,
            LinkedCorrectiveTasks = top20Tasks
        };

        var handler = new GetFindingByIdQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _findingQueries, _currentUser);
        var result = await handler.Handle(new GetFindingByIdQuery(_primaryOrchard.Id, findingId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Observations, Has.Count.EqualTo(50));
            Assert.That(result.Value.TotalObservationCount, Is.EqualTo(60));
            Assert.That(result.Value.IsObservationListTruncated, Is.True);

            Assert.That(result.Value.LinkedCorrectiveTasks, Has.Count.EqualTo(20));
            Assert.That(result.Value.TotalCorrectiveTaskCount, Is.EqualTo(25));
            Assert.That(result.Value.IsCorrectiveTaskListTruncated, Is.True);

            Assert.That(result.Value.Description, Has.Length.EqualTo(800));
            Assert.That(result.Value.Notes, Has.Length.EqualTo(600));
        });
    }

    [Test]
    public async Task UT_FND_019_GetFindingById_ForeignOrMissingFinding_ReturnsFindingNotFound()
    {
        var handler = new GetFindingByIdQueryHandler(new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards }, _findingQueries, _currentUser);
        var result = await handler.Handle(new GetFindingByIdQuery(_primaryOrchard.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
        });
    }

    private CreateFindingCommandHandler CreateCreateHandler() =>
        new(
            _orchardRepo,
            _zoneRepo,
            _rowRepo,
            _plantRepo,
            _inspectionRepo,
            _findingRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    private FindingSummaryResponse CreateSummary(FindingStatus status, DateOnly? resolvedDate = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            RecordedDate = TodayInVietnam,
            Status = status,
            AffectedScope = InspectionScope.Zone,
            AffectedZoneId = _zoneNorth.Id,
            TargetDisplayName = "Zone North",
            DescriptionSnippet = "Sample finding",
            ObservationCount = 1,
            HasLinkedCorrectiveTasks = status != FindingStatus.OpenMonitoring,
            ResolvedDate = resolvedDate
        };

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

    private sealed class FakeInspectionResultRepository : IInspectionResultRepository
    {
        public List<InspectionResult> Inspections { get; } = [];

        public Task<InspectionResult?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Inspections.FirstOrDefault(i => i.Id == id));

        public Task AddAsync(InspectionResult inspectionResult, CancellationToken ct = default)
        {
            Inspections.Add(inspectionResult);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFindingRepository : IFindingRepository
    {
        public List<Finding> Findings { get; } = [];
        public int AddCallCount { get; private set; }

        public Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task AddAsync(Finding finding, CancellationToken ct = default)
        {
            AddCallCount++;
            if (finding.RowVersion.Length == 0)
            {
                typeof(Finding).GetProperty(nameof(Finding.RowVersion))!.SetValue(finding, DefaultRowVersion.ToArray());
            }

            Findings.Add(finding);
            return Task.CompletedTask;
        }

        public void TouchRowVersion(Finding finding, byte[] expectedRowVersion)
        {
        }
    }

    private sealed class FakeFindingQueries : IFindingQueries
    {
        public List<FindingSummaryResponse> Items { get; } = [];
        public Dictionary<(Guid OrchardId, Guid FindingId), FindingDetailResponse> Details { get; } = [];

        public Task<PaginatedList<FindingSummaryResponse>> GetPagedAsync(
            Guid orchardId,
            int pageNumber,
            int pageSize,
            IReadOnlyList<FindingStatus>? statuses,
            bool? isUnresolved,
            InspectionScope? affectedScope,
            DateOnly? fromDate,
            DateOnly? toDate,
            CancellationToken ct = default)
        {
            IEnumerable<FindingSummaryResponse> query = Items;

            if (isUnresolved == true)
            {
                query = query.Where(f => f.Status != FindingStatus.Resolved);
            }

            if (statuses is { Count: > 0 })
            {
                var statusSet = statuses.ToHashSet();
                query = query.Where(f => statusSet.Contains(f.Status));
            }

            if (affectedScope.HasValue)
            {
                query = query.Where(f => f.AffectedScope == affectedScope.Value);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(f => f.RecordedDate >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                query = query.Where(f => f.RecordedDate <= toDate.Value);
            }

            var filtered = query.ToList();
            var paged = filtered.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new PaginatedList<FindingSummaryResponse>(paged, filtered.Count, pageNumber, pageSize));
        }

        public Task<FindingDetailResponse?> GetByIdAsync(Guid orchardId, Guid findingId, CancellationToken ct = default) =>
            Task.FromResult(Details.TryGetValue((orchardId, findingId), out var detail) ? detail : null);
    }
}
