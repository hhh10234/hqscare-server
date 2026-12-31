using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class CreateCropSeasonCommandHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private FakeCropSeasonRepository _cropSeasonRepo = null!;
    private FakeCropSeasonQueries _cropSeasonQueries = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeZoneRepository _zoneRepo = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeVarietyLifecycleRepository _lifecycleRepo = null!;
    private FakeProtocolAdoptionRepository _adoptionRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;

    private Guid _ownerId;
    private Guid _foreignOwnerId;
    private Guid _varietyId;
    private MemberOrchard _targetOrchard = null!;
    private MemberOrchard _otherOwnedOrchard = null!;
    private MemberOrchard _foreignOrchard = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _foreignOwnerId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();

        _cropSeasonRepo = new FakeCropSeasonRepository();
        _cropSeasonQueries = new FakeCropSeasonQueries();
        _orchardRepo = new FakeMemberOrchardRepository();
        _zoneRepo = new FakeZoneRepository();
        _varietyQueries = new FakeVarietyQueries();
        _adoptionRepo = new FakeProtocolAdoptionRepository();
        _lifecycleRepo = new FakeVarietyLifecycleRepository(_adoptionRepo);
        _historyRepo = new FakeChangeHistoryRepository();

        _targetOrchard = MemberOrchard.Create("Target Orchard", "123 Farm Rd", ownerId: _ownerId);
        _otherOwnedOrchard = MemberOrchard.Create("Other Owned Orchard", "456 Farm Rd", ownerId: _ownerId);
        _foreignOrchard = MemberOrchard.Create("Foreign Orchard", "789 Farm Rd", ownerId: _foreignOwnerId);

        _orchardRepo.Orchards.Add(_targetOrchard);
        _orchardRepo.Orchards.Add(_otherOwnedOrchard);
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _varietyQueries.Varieties[_varietyId] = new VarietyResponse(
            _varietyId,
            Guid.NewGuid(),
            "Fruit",
            "Mango Variety",
            "Description",
            MasterDataStatus.Active,
            [1, 2, 3, 4, 5, 6, 7, 8]);
    }

    private CreateCropSeasonCommandHandler CreateHandler(TimeProvider? clock = null)
    {
        return new CreateCropSeasonCommandHandler(
            _cropSeasonRepo,
            _cropSeasonQueries,
            _orchardRepo,
            _zoneRepo,
            _varietyQueries,
            _lifecycleRepo,
            _historyRepo,
            new FakeCurrentUser(_ownerId, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]),
            clock ?? TimeProvider.System,
            new FakeClientIpProvider("127.0.0.1"),
            _adoptionRepo);
    }

    private static Zone CreateZone(Guid memberOrchardId)
    {
        var coords = new Coordinate[]
        {
            new(105.71, 10.01),
            new(105.73, 10.01),
            new(105.73, 10.03),
            new(105.71, 10.03),
            new(105.71, 10.01)
        };

        return Zone.Create(memberOrchardId, "Zone Name", GeometryFactory.CreatePolygon(coords));
    }

    [Test]
    public async Task Handle_ZoneBelongsToDifferentOrchardOfSameOwner_Returns404ZoneNotFound()
    {
        var zoneInOtherOwnedOrchard = CreateZone(_otherOwnedOrchard.Id);
        _zoneRepo.Zones.Add(zoneInOtherOwnedOrchard);

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInOtherOwnedOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: Guid.NewGuid(),
            BaselineLifecycleId: Guid.NewGuid(),
            InitialSeasonalStageId: Guid.NewGuid(),
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task Handle_ZoneBelongsToDifferentOwnerOrchard_Returns404ZoneNotFound()
    {
        var zoneInForeignOrchard = CreateZone(_foreignOrchard.Id);
        _zoneRepo.Zones.Add(zoneInForeignOrchard);

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInForeignOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: Guid.NewGuid(),
            BaselineLifecycleId: Guid.NewGuid(),
            InitialSeasonalStageId: Guid.NewGuid(),
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(zoneInForeignOrchard.Id).Code));
        });
    }

    [Test]
    public async Task Handle_DesignatedProtocolExcludesTargetOrchard_ReturnsNotFoundWithoutWrites()
    {
        var zoneInTargetOrchard = CreateZone(_targetOrchard.Id);
        _zoneRepo.Zones.Add(zoneInTargetOrchard);

        var effectiveDate = new DateOnly(2026, 1, 1);
        var approvedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var baseline = VarietyLifecycle.CreatePublished(
            _varietyId,
            "VG-MANGO-DESIGNATED",
            "Designated Mango VietGAP Protocol",
            effectiveDate,
            effectiveDate,
            Guid.NewGuid(),
            "Cooperative Representative",
            "Chief Agronomist",
            "VG-CERT-001",
            approvedAt,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var lifecycleStage = baseline.AddLifecycleStage(1, "Productive tree").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Flowering").Value;
        _lifecycleRepo.Lifecycles.Add(baseline);
        _adoptionRepo.Adoptions.Add(ProtocolAdoption.Create(baseline.Id, _otherOwnedOrchard.Id, approvedAt));

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInTargetOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: lifecycleStage.Id,
            BaselineLifecycleId: baseline.Id,
            InitialSeasonalStageId: seasonalStage.Id,
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
            Assert.That(_cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(_historyRepo.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_DraftProtocol_ReturnsNotFoundWithoutWrites()
    {
        var zoneInTargetOrchard = CreateZone(_targetOrchard.Id);
        _zoneRepo.Zones.Add(zoneInTargetOrchard);

        var baseline = VarietyLifecycle.CreateDraft(
            _varietyId,
            "VG-MANGO-DRAFT",
            "Draft Mango VietGAP Protocol",
            new DateOnly(2026, 1, 1)).Value;
        var lifecycleStage = baseline.AddLifecycleStage(1, "Productive tree").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Flowering").Value;
        _lifecycleRepo.Lifecycles.Add(baseline);

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInTargetOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: lifecycleStage.Id,
            BaselineLifecycleId: baseline.Id,
            InitialSeasonalStageId: seasonalStage.Id,
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
            Assert.That(_cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(_historyRepo.Entries, Is.Empty);
        });
    }

    [TestCase(-1, false, "CropSeason.ProtocolNotEffective")]
    [TestCase(0, false, null)]
    [TestCase(1, false, null)]
    [TestCase(0, true, "VarietyLifecycle.NotFound")]
    public async Task Handle_ScheduledProtocol_UsesVietnamMidnightAndRequiresDelivery(
        long ticksFromEffectiveTime, bool legacyAdoption, string? expectedErrorCode)
    {
        var zone = CreateZone(_targetOrchard.Id);
        _zoneRepo.Zones.Add(zone);
        var effectiveDate = new DateOnly(2026, 12, 22);
        var effectiveTime = new DateTimeOffset(2026, 12, 21, 17, 0, 0, TimeSpan.Zero);
        var approvedAt = effectiveTime.AddHours(-1);
        var protocol = VarietyLifecycle.CreatePublished(
            _varietyId, "VG-MANGO", "Mango VietGAP Protocol",
            effectiveDate, effectiveDate.AddDays(-1), Guid.NewGuid(),
            "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", approvedAt,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var stage = protocol.AddLifecycleStage(1, "Productive tree").Value;
        var seasonalStage = stage.AddSeasonalStage(1, "Flowering").Value;
        Assert.That(protocol.IsCurrent, Is.False);
        _lifecycleRepo.Lifecycles.Add(protocol);
        var assignmentDate = legacyAdoption ? approvedAt.AddMinutes(15) : approvedAt;
        var adoption = ProtocolAdoption.Create(protocol.Id, _targetOrchard.Id, assignmentDate);
        if (legacyAdoption)
        {
            // Migration #99 inferred adoption from a season pin without an acknowledging user.
            adoption.MarkSeasonApplied(Guid.NewGuid());
        }
        _adoptionRepo.Adoptions.Add(adoption);
        var handler = CreateHandler(new FakeTimeProvider(effectiveTime.AddTicks(ticksFromEffectiveTime)));
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zone.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: stage.Id,
            BaselineLifecycleId: protocol.Id,
            InitialSeasonalStageId: seasonalStage.Id,
            SeasonName: "Winter Season 2026",
            StartDate: effectiveDate);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.EqualTo(expectedErrorCode is null));
        if (expectedErrorCode is null)
        {
            Assert.That(result.Value.BaselineLifecycleId, Is.EqualTo(protocol.Id));
        }
        else
        {
            Assert.That(result.Error.Code, Is.EqualTo(expectedErrorCode));
            Assert.That(_cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(_historyRepo.Entries, Is.Empty);
        }
    }

    private sealed class FakeCropSeasonRepository : ICropSeasonRepository
    {
        public List<CropSeason> CropSeasons { get; } = [];
        public bool HasActiveSeasonResult { get; set; }

        public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.ZoneId == zoneId && x.VarietyId == varietyId && x.Status == CropSeasonStatus.Active));

        public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActiveSeasonResult);

        public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
        {
            CropSeasons.Add(cropSeason);
            return Task.CompletedTask;
        }

        public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages)
        {
        }
    }

    private sealed class FakeCropSeasonQueries : ICropSeasonQueries
    {
        public bool HasActivePlantsResult { get; set; } = true;

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActivePlantsResult);

        public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
            Task.FromResult<CropSeasonDetailResponse?>(null);

        public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(
            GetCropSeasonsPagedQuery query,
            Guid ownerId,
            CancellationToken ct = default) =>
            Task.FromResult(new PaginatedList<CropSeasonSummaryResponse>([], 0, query.PageNumber, query.PageSize));

        public Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
            Guid cropSeasonId, Guid ownerId, DateOnly todayVn, int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
            Guid cropSeasonId, Guid ownerId, int limit, AdjustmentHistoryCursor? cursor, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
