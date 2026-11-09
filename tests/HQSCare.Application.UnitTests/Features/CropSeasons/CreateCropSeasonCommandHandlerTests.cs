using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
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
        _lifecycleRepo = new FakeVarietyLifecycleRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _targetOrchard = MemberOrchard.Create("ORC-TGT", "Target Orchard", "123 Farm Rd", ownerId: _ownerId);
        _otherOwnedOrchard = MemberOrchard.Create("ORC-OWN2", "Other Owned Orchard", "456 Farm Rd", ownerId: _ownerId);
        _foreignOrchard = MemberOrchard.Create("ORC-FOR", "Foreign Orchard", "789 Farm Rd", ownerId: _foreignOwnerId);

        _orchardRepo.Orchards.Add(_targetOrchard);
        _orchardRepo.Orchards.Add(_otherOwnedOrchard);
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _varietyQueries.Varieties[_varietyId] = new VarietyDto(
            _varietyId,
            Guid.NewGuid(),
            "Fruit",
            "VAR-01",
            "Mango Variety",
            "Description",
            MasterDataStatus.Active,
            [1, 2, 3, 4, 5, 6, 7, 8]);
    }

    private CreateCropSeasonCommandHandler CreateHandler()
    {
        return new CreateCropSeasonCommandHandler(
            _cropSeasonRepo,
            _cropSeasonQueries,
            _orchardRepo,
            _zoneRepo,
            _varietyQueries,
            _lifecycleRepo,
            _historyRepo,
            new FakeCurrentUser(_ownerId),
            TimeProvider.System,
            new FakeClientIpProvider("127.0.0.1"));
    }

    private static Zone CreateZone(Guid memberOrchardId, string code = "ZN-01")
    {
        var coords = new Coordinate[]
        {
            new(105.71, 10.01),
            new(105.73, 10.01),
            new(105.73, 10.03),
            new(105.71, 10.03),
            new(105.71, 10.01)
        };

        return Zone.Create(memberOrchardId, code, "Zone Name", GeometryFactory.CreatePolygon(coords));
    }

    [Test]
    public async Task Handle_ZoneBelongsToDifferentOrchardOfSameOwner_Returns400CrossOrchardExpense()
    {
        var zoneInOtherOwnedOrchard = CreateZone(_otherOwnedOrchard.Id, "ZN-OWN2");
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
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.CrossOrchardExpense.Code));
        });
    }

    [Test]
    public async Task Handle_ZoneBelongsToDifferentOwnerOrchard_Returns404ZoneNotFound()
    {
        var zoneInForeignOrchard = CreateZone(_foreignOrchard.Id, "ZN-FOR");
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
    public async Task Handle_BaselineLifecycleBelongsToDifferentOrchardOfSameOwner_Returns400CrossOrchardExpense()
    {
        var zoneInTargetOrchard = CreateZone(_targetOrchard.Id, "ZN-TGT");
        _zoneRepo.Zones.Add(zoneInTargetOrchard);

        var baselineInOtherOwnedOrchard = VarietyLifecycle.Create(
            _otherOwnedOrchard.Id,
            _varietyId,
            new DateOnly(2026, 1, 1)).Value;
        _lifecycleRepo.Lifecycles.Add(baselineInOtherOwnedOrchard);

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInTargetOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: Guid.NewGuid(),
            BaselineLifecycleId: baselineInOtherOwnedOrchard.Id,
            InitialSeasonalStageId: Guid.NewGuid(),
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.CrossOrchardExpense.Code));
        });
    }

    [Test]
    public async Task Handle_BaselineLifecycleBelongsToDifferentOwnerOrchard_Returns404VarietyLifecycleNotFound()
    {
        var zoneInTargetOrchard = CreateZone(_targetOrchard.Id, "ZN-TGT");
        _zoneRepo.Zones.Add(zoneInTargetOrchard);

        var baselineInForeignOrchard = VarietyLifecycle.Create(
            _foreignOrchard.Id,
            _varietyId,
            new DateOnly(2026, 1, 1)).Value;
        _lifecycleRepo.Lifecycles.Add(baselineInForeignOrchard);

        var handler = CreateHandler();
        var command = new CreateCropSeasonCommand(
            MemberOrchardId: _targetOrchard.Id,
            ZoneId: zoneInTargetOrchard.Id,
            VarietyId: _varietyId,
            CurrentLifecycleStageId: Guid.NewGuid(),
            BaselineLifecycleId: baselineInForeignOrchard.Id,
            InitialSeasonalStageId: Guid.NewGuid(),
            SeasonName: "Spring Season 2026",
            StartDate: new DateOnly(2026, 3, 1));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFound(baselineInForeignOrchard.Id).Code));
        });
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

        public Task<CropSeasonDetailDto?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
            Task.FromResult<CropSeasonDetailDto?>(null);

        public Task<PaginatedList<CropSeasonSummaryDto>> GetPagedAsync(
            GetCropSeasonsPagedQuery query,
            Guid ownerId,
            CancellationToken ct = default) =>
            Task.FromResult(new PaginatedList<CropSeasonSummaryDto>([], 0, query.PageNumber, query.PageSize));
    }
}
