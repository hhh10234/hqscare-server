using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Findings.Commands.AddFindingObservation;
using HQSCare.Application.Features.Findings.Commands.ResolveFinding;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Findings;

[TestFixture]
public sealed class FindingObservationAndResolutionTests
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

    private Guid _ownerAId;
    private Guid _ownerBId;
    private MemberOrchard _primaryOrchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zoneNorth = null!;
    private Zone _foreignZone = null!;

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private TrackingFindingRepository _findingRepo = null!;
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
        _historyRepo = new FakeChangeHistoryRepository();

        _primaryOrchard = MemberOrchard.Create("ORC-A", "Primary Orchard", "Ben Tre");
        _primaryOrchard.AssignOwner(_ownerAId);
        _orchardRepo.Orchards.Add(_primaryOrchard);

        _foreignOrchard = MemberOrchard.Create("ORC-B", "Foreign Orchard", "Tien Giang");
        _foreignOrchard.AssignOwner(_ownerBId);
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _zoneNorth = Zone.Create(_primaryOrchard.Id, "ZN-01", "Zone North", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _foreignZone = Zone.Create(_foreignOrchard.Id, "ZN-F1", "Foreign Zone", CreatePolygon(106.2, 10.2, 106.3, 10.3));
    }

    [Test]
    public async Task UT_OBS_001_AddObservation_OnOpenMonitoring_InvokesTouchRowVersionAndKeepsOpenMonitoring()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var command = new AddFindingObservationCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam,
            "Mild pest activity observed",
            InitialTokenBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(1));
            Assert.That(_findingRepo.LastTouchedFinding, Is.SameAs(finding));
            Assert.That(_findingRepo.LastExpectedRowVersion, Is.EqualTo(InitialTokenBytes));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(finding.Observations, Has.Count.EqualTo(1));
            Assert.That(finding.Observations.Single().Observation, Is.EqualTo("Mild pest activity observed"));
            Assert.That(result.Value.FindingId, Is.EqualTo(finding.Id));
            Assert.That(result.Value.ObservationDate, Is.EqualTo(TodayInVietnam));
        });
    }

    [Test]
    public async Task UT_OBS_002_AddObservation_OnUnderTreatment_InvokesTouchRowVersionAndKeepsUnderTreatment()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var command = new AddFindingObservationCommand(
            _primaryOrchard.Id,
            finding.Id,
            TodayInVietnam,
            "Follow-up check shows improvement",
            InitialTokenBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(1));
            Assert.That(_findingRepo.LastTouchedFinding, Is.SameAs(finding));
            Assert.That(_findingRepo.LastExpectedRowVersion, Is.EqualTo(InitialTokenBytes));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(finding.Observations, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_OBS_003_AddObservation_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var openFinding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var resolvedFinding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var subcaseA = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, openFinding.Id, TodayInVietnam, "Stale on open", StaleTokenBase64),
            CancellationToken.None);

        var subcaseB = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, resolvedFinding.Id, TodayInVietnam, "Stale on resolved", StaleTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(subcaseA.IsFailure, Is.True);
            Assert.That(subcaseA.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));

            Assert.That(subcaseB.IsFailure, Is.True);
            Assert.That(subcaseB.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(subcaseB.Error.Code, Is.Not.EqualTo(FindingErrors.AlreadyResolved.Code));

            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(0));
            Assert.That(openFinding.Observations, Is.Empty);
            Assert.That(resolvedFinding.Observations, Is.Empty);
        });
    }

    [Test]
    public async Task UT_OBS_004_AddObservation_ResolvedWithMatchingToken_ReturnsAlreadyResolved()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var result = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, finding.Id, TodayInVietnam, "Post-resolution note", InitialTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.AlreadyResolved.Code));
            Assert.That(finding.Observations, Is.Empty);
        });
    }

    [Test]
    public async Task UT_OBS_005_AddObservationValidator_RowVersionPresenceAnd8ByteBase64Validation()
    {
        var validator = new AddFindingObservationCommandValidator(_timeProvider);
        var baseCmd = new AddFindingObservationCommand(
            _primaryOrchard.Id,
            Guid.NewGuid(),
            TodayInVietnam,
            "Valid note",
            InitialTokenBase64);

        var nullToken = await validator.ValidateAsync(baseCmd with { RowVersion = null });
        var emptyToken = await validator.ValidateAsync(baseCmd with { RowVersion = string.Empty });
        var whitespaceToken = await validator.ValidateAsync(baseCmd with { RowVersion = "   " });
        var malformedToken = await validator.ValidateAsync(baseCmd with { RowVersion = "not-base64!" });
        var fiveByteToken = await validator.ValidateAsync(baseCmd with { RowVersion = Convert.ToBase64String([1, 2, 3, 4, 5]) });
        var tenByteToken = await validator.ValidateAsync(baseCmd with { RowVersion = Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]) });
        var validToken = await validator.ValidateAsync(baseCmd);

        Assert.Multiple(() =>
        {
            Assert.That(nullToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionRequired), Is.True);
            Assert.That(emptyToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionRequired), Is.True);
            Assert.That(whitespaceToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionRequired), Is.True);
            Assert.That(malformedToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionInvalidFormat), Is.True);
            Assert.That(fiveByteToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionInvalidFormat), Is.True);
            Assert.That(tenByteToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionInvalidFormat), Is.True);
            Assert.That(validToken.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_OBS_006_AddObservationValidator_DateAndObservationTextTrimBounds()
    {
        var validator = new AddFindingObservationCommandValidator(_timeProvider);
        var baseCmd = new AddFindingObservationCommand(
            _primaryOrchard.Id,
            Guid.NewGuid(),
            TodayInVietnam,
            "Valid note",
            InitialTokenBase64);

        var missingDate = await validator.ValidateAsync(baseCmd with { ObservationDate = null });
        var futureDate = await validator.ValidateAsync(baseCmd with { ObservationDate = TodayInVietnam.AddDays(1) });
        var nullText = await validator.ValidateAsync(baseCmd with { Observation = null });
        var blankText = await validator.ValidateAsync(baseCmd with { Observation = "   " });
        var tooLongText = await validator.ValidateAsync(baseCmd with { Observation = new string('o', 1001) });
        var exactTrimmedText = await validator.ValidateAsync(baseCmd with { Observation = $"  {new string('o', 1000)}  " });

        Assert.Multiple(() =>
        {
            Assert.That(missingDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ObservationDateRequired), Is.True);
            Assert.That(futureDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ObservationDateFutureDateNotAllowed), Is.True);
            Assert.That(nullText.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ObservationRequired), Is.True);
            Assert.That(blankText.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ObservationRequired), Is.True);
            Assert.That(tooLongText.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ObservationTooLong), Is.True);
            Assert.That(exactTrimmedText.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_OBS_007_AddObservation_ReturnsDeferredOwnCommitUpdatedFindingRowVersion()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var result = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, finding.Id, TodayInVietnam, "Check token", InitialTokenBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);

        // Simulate SaveChanges updating Finding.RowVersion on SQL Server commit before response serialization.
        TrackingFindingRepository.SetRowVersion(finding, RotatedTokenBytes);

        Assert.That(result.Value.UpdatedFindingRowVersion, Is.EqualTo(RotatedTokenBase64));
    }

    [Test]
    public async Task UT_OBS_008_AddObservation_ForeignOrMissingFinding_ReturnsFindingNotFound()
    {
        var foreignFinding = SeedFinding(_foreignOrchard.Id, _foreignZone, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateAddObservationHandler();

        var foreignResult = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, foreignFinding.Id, TodayInVietnam, "Cross tenant", InitialTokenBase64),
            CancellationToken.None);

        var missingResult = await handler.Handle(
            new AddFindingObservationCommand(_primaryOrchard.Id, Guid.NewGuid(), TodayInVietnam, "Missing", InitialTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task UT_RES_001_ResolveFinding_WithoutConcludingObservation_MarksResolvedAndRotatesToken()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var result = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, finding.Id, TodayInVietnam, null, InitialTokenBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        TrackingFindingRepository.SetRowVersion(finding, RotatedTokenBytes);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(result.Value.ResolvedDate, Is.EqualTo(TodayInVietnam));
            Assert.That(result.Value.RowVersion, Is.EqualTo(RotatedTokenBase64));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(finding.ResolvedDate, Is.EqualTo(TodayInVietnam));
            Assert.That(finding.Observations, Is.Empty);
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(1));
            Assert.That(_findingRepo.LastExpectedRowVersion, Is.EqualTo(InitialTokenBytes));
        });
    }

    [Test]
    public async Task UT_RES_002_ResolveFinding_WithNonBlankConcludingObservation_PersistsOneChildObservation()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var result = await handler.Handle(
            new ResolveFindingCommand(
                _primaryOrchard.Id,
                finding.Id,
                TodayInVietnam,
                "Pest completely eradicated after spray",
                InitialTokenBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(finding.Observations, Has.Count.EqualTo(1));
            Assert.That(finding.Observations.Single().Observation, Is.EqualTo("Pest completely eradicated after spray"));
            Assert.That(finding.Observations.Single().ObservationDate, Is.EqualTo(TodayInVietnam));
        });
    }

    [Test]
    public async Task UT_RES_003_ResolveFinding_WithWhitespaceConcludingObservation_NormalizesNullWithZeroChildEntities()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var result = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, finding.Id, TodayInVietnam, "   ", InitialTokenBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(finding.Observations, Is.Empty);
        });
    }

    [Test]
    public async Task UT_RES_004_ResolveFinding_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var activeFinding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.UnderTreatment, InitialTokenBytes);
        var resolvedFinding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var subcaseA = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, activeFinding.Id, TodayInVietnam, null, StaleTokenBase64),
            CancellationToken.None);

        var subcaseB = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, resolvedFinding.Id, TodayInVietnam, null, StaleTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(subcaseA.IsFailure, Is.True);
            Assert.That(subcaseA.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(subcaseB.IsFailure, Is.True);
            Assert.That(subcaseB.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(subcaseB.Error.Code, Is.Not.EqualTo(FindingErrors.AlreadyResolved.Code));
            Assert.That(_findingRepo.TouchRowVersionCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_RES_005_ResolveFinding_AlreadyResolvedWithMatchingToken_ReturnsAlreadyResolved()
    {
        var finding = SeedFinding(_primaryOrchard.Id, _zoneNorth, FindingStatus.Resolved, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var result = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, finding.Id, TodayInVietnam, null, InitialTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.AlreadyResolved.Code));
        });
    }

    [Test]
    public async Task UT_RES_006_ResolveFindingValidator_DateTokenAndOptionalConcludingObservationBounds()
    {
        var validator = new ResolveFindingCommandValidator(_timeProvider);
        var baseCmd = new ResolveFindingCommand(
            _primaryOrchard.Id,
            Guid.NewGuid(),
            TodayInVietnam,
            null,
            InitialTokenBase64);

        var missingDate = await validator.ValidateAsync(baseCmd with { ResolvedDate = null });
        var futureDate = await validator.ValidateAsync(baseCmd with { ResolvedDate = TodayInVietnam.AddDays(1) });
        var nullToken = await validator.ValidateAsync(baseCmd with { RowVersion = null });
        var badToken = await validator.ValidateAsync(baseCmd with { RowVersion = "bad!" });
        var nullNote = await validator.ValidateAsync(baseCmd with { ConcludingObservation = null });
        var blankNote = await validator.ValidateAsync(baseCmd with { ConcludingObservation = "   " });
        var tooLongNote = await validator.ValidateAsync(baseCmd with { ConcludingObservation = new string('r', 1001) });
        var exactTrimmedNote = await validator.ValidateAsync(baseCmd with { ConcludingObservation = $"  {new string('r', 1000)}  " });

        Assert.Multiple(() =>
        {
            Assert.That(missingDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ResolvedDateRequired), Is.True);
            Assert.That(futureDate.Errors.Any(e => e.ErrorCode == FindingValidationCodes.ResolvedDateFutureDateNotAllowed), Is.True);
            Assert.That(nullToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionRequired), Is.True);
            Assert.That(badToken.Errors.Any(e => e.ErrorCode == FindingValidationCodes.RowVersionInvalidFormat), Is.True);
            Assert.That(nullNote.IsValid, Is.True);
            Assert.That(blankNote.IsValid, Is.True);
            Assert.That(
                tooLongNote.Errors.Any(e =>
                    e.ErrorCode == FindingValidationCodes.ObservationTooLong &&
                    string.Equals(e.PropertyName, nameof(ResolveFindingCommand.ConcludingObservation), StringComparison.Ordinal)),
                Is.True);
            Assert.That(exactTrimmedNote.IsValid, Is.True);
        });
    }

    [Test]
    public async Task UT_RES_007_ResolveFinding_ForeignOrMissingFinding_ReturnsFindingNotFound()
    {
        var foreignFinding = SeedFinding(_foreignOrchard.Id, _foreignZone, FindingStatus.OpenMonitoring, InitialTokenBytes);
        var handler = CreateResolveHandler();

        var foreignResult = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, foreignFinding.Id, TodayInVietnam, null, InitialTokenBase64),
            CancellationToken.None);

        var missingResult = await handler.Handle(
            new ResolveFindingCommand(_primaryOrchard.Id, Guid.NewGuid(), TodayInVietnam, null, InitialTokenBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
        });
    }

    private AddFindingObservationCommandHandler CreateAddObservationHandler() =>
        new(_orchardRepo, _findingRepo, _historyRepo, _currentUser, _timeProvider, _clientIpProvider);

    private ResolveFindingCommandHandler CreateResolveHandler() =>
        new(_orchardRepo, _findingRepo, _historyRepo, _currentUser, _timeProvider, _clientIpProvider);

    private Finding SeedFinding(Guid orchardId, Zone zone, FindingStatus initialStatus, byte[] rowVersion)
    {
        var finding = Finding.Create(
            orchardId,
            TodayInVietnam.AddDays(-2),
            InspectionScope.Zone,
            "Initial description",
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        if (initialStatus == FindingStatus.UnderTreatment)
        {
            finding.MarkUnderTreatment();
        }
        else if (initialStatus == FindingStatus.Resolved)
        {
            finding.Resolve(TodayInVietnam.AddDays(-1));
        }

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
        public Finding? LastTouchedFinding { get; private set; }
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
            LastTouchedFinding = finding;
            LastExpectedRowVersion = [.. expectedRowVersion];
        }

        public static void SetRowVersion(Finding finding, byte[] rowVersion) =>
            typeof(Finding).GetProperty(nameof(Finding.RowVersion))!.SetValue(finding, rowVersion.ToArray());
    }
}
