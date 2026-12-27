using HQSCare.Domain.Errors;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed partial class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
    private const string _validRowVersion = "AQIDBAUGBwg=";
    private const string _staleRowVersion = "CAcGBQQDAgE=";
    private static readonly byte[] _validRowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _v2RowVersionBytes = [2, 3, 4, 5, 6, 7, 8, 9];
    private static readonly byte[] _staleRowVersionBytes = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] _threeRowVersionBytes = [1, 2, 3];
    private static readonly double[] _pointCoordinates = [106.15, 10.15];
    private static readonly DateTimeOffset _vlcUtcNow = new(2026, 11, 7, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _csnVietnamApplyUtcNow = new(2026, 11, 15, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly _csnVietnamApplyDate = new(2026, 11, 16);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Coordinate[] _zoneCoordinates =
    [
        new(105.71, 10.01),
        new(105.73, 10.01),
        new(105.73, 10.03),
        new(105.71, 10.03),
        new(105.71, 10.01)
    ];

    private static readonly string?[] _nullEmptyWhitespaceValues = [null, string.Empty, "   "];
    private static readonly int[] _nonPositiveStageOrders = [0, -1];
    private static readonly decimal[] _invalidQuantityValues =
        [0m, -1.5m, 100_000_000_000_000m, decimal.MaxValue, decimal.MinValue];
    private static readonly decimal[] _validQuantityValues = [0.0001m, 99_999_999_999_999.9999m];
    private static readonly string[] _invalidRowVersionFormatInputs = ["not-base64!", Convert.ToBase64String(_threeRowVersionBytes)];
    private static readonly string[] _applyExpectedWarningsEmpty = [];
    private static readonly string[] _applyExpectedWarningsNoActions = ["Initial seasonal stage contains no care actions."];

    private static void SetId<T>(T entity, Guid id) where T : BaseEntity =>
        typeof(BaseEntity<Guid>).GetProperty(nameof(BaseEntity.Id))!.SetValue(entity, id);

    private static void SetRowVersion<T>(T entity, byte[] bytes) =>
        typeof(T).GetProperty("RowVersion")!.SetValue(entity, bytes);

    private static VarietyResponse ActiveVariety(Guid varietyId, string name = "Mango Variety") =>
        new(varietyId, Guid.NewGuid(), "Fruit", name, "Description", MasterDataStatus.Active, _validRowVersionBytes);

    private static Zone CreateZoneForOrchard(MemberOrchard orchard, string name)
    {
        var zone = Zone.Create(orchard.Id, name, _geometryFactory.CreatePolygon(_zoneCoordinates));
        typeof(Zone).GetProperty(nameof(Zone.MemberOrchard))!.SetValue(zone, orchard);
        return zone;
    }

    private static List<CreateLifecycleStageInput> BuildTwoStageMangoStages(Guid? inventoryItemId = null) =>
    [
        new CreateLifecycleStageInput
        {
            StageOrder = 30,
            StageName = "Productive tree",
            TechnicalGuidance = "Monitor fruit set",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 20,
                    StageName = "Harvest",
                    CareActions = []
                },
                new CreateSeasonalStageInput
                {
                    StageOrder = 10,
                    StageName = "Vegetative",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            Milestone = null,
                            Instructions = "Water deeply",
                            DefaultInputProductId = inventoryItemId ?? Guid.NewGuid(),
                            DefaultQuantity = 2.5000m
                        },
                        new CreateCareActionInput
                        {
                            CareType = "Pruning",
                            Recurrence = "OneTime",
                            CycleIntervalDays = null,
                            Milestone = "Day 14",
                            Instructions = "Trim lower shoots",
                            DefaultInputProductId = null,
                            DefaultQuantity = null
                        }
                    ]
                }
            ]
        },
        new CreateLifecycleStageInput
        {
            StageOrder = 10,
            StageName = "Young tree",
            TechnicalGuidance = "Establish roots",
            SeasonalStages = []
        }
    ];

    private static CreateVarietyLifecycleCommand BuildTwoStageCreateCommand(
        Guid? varietyId = null,
        DateOnly? effectiveDate = null,
        List<CreateLifecycleStageInput>? stages = null) =>
        new(
            varietyId ?? Guid.NewGuid(),
            effectiveDate ?? new DateOnly(2026, 1, 1),
            stages ?? BuildTwoStageMangoStages(),
            ProtocolCode: "VG-MANGO-001",
            ProtocolName: "Mango VietGAP Protocol",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-001");

    private static UpdateVarietyLifecycleCommand BuildTwoStageUpdateCommand(
        Guid? id = null,
        DateOnly? effectiveDate = null,
        string? rowVersion = _validRowVersion,
        string? reason = null,
        List<CreateLifecycleStageInput>? stages = null) =>
        new(
            id ?? Guid.NewGuid(),
            effectiveDate ?? new DateOnly(2026, 6, 1),
            rowVersion,
            reason,
            stages ?? BuildTwoStageMangoStages(),
            ProtocolName: "Mango VietGAP Protocol v2",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-002",
            ChangeSummary: "Annual revision summary");

    private static List<CreateLifecycleStageInput> MutateCareActionZero(Func<CreateCareActionInput, CreateCareActionInput> mutate)
    {
        var stages = BuildTwoStageMangoStages();
        var stage0 = stages[0];
        var seasonal1 = stage0.SeasonalStages![1];
        var action0 = seasonal1.CareActions![0];
        var action1 = seasonal1.CareActions[1];

        stages[0] = stage0 with
        {
            SeasonalStages =
            [
                stage0.SeasonalStages[0],
                seasonal1 with { CareActions = [mutate(action0), action1] }
            ]
        };

        return stages;
    }

    private static CreateCropSeasonCommand BuildValidCreateCropSeasonCommand(
        Guid orchardId,
        Guid zoneId,
        Guid varietyId,
        Guid lifecycleStageId,
        Guid baselineId,
        Guid initialSeasonalStageId,
        DateOnly? endDate = null,
        string seasonName = "Spring Mango Season 2026") =>
        new(
            orchardId,
            zoneId,
            varietyId,
            lifecycleStageId,
            baselineId,
            initialSeasonalStageId,
            seasonName,
            new DateOnly(2026, 11, 15),
            endDate);

    private static (
        VarietyLifecycle Baseline,
        LifecycleStage LifecycleStage,
        SeasonalStage SeasonalStage1,
        SeasonalStage SeasonalStage2,
        CareAction RecurringAction,
        CareAction OneTimeAction) BuildCropSeasonBaseline(
        Guid orchardId,
        Guid varietyId,
        int version = 1,
        bool includeInitialActions = true)
    {
        var date = new DateOnly(2026, 1, 1);
        var baseline = VarietyLifecycle.CreatePublished(varietyId, "VG-CROP-SEASON", "Crop season protocol",
            date, date, orchardId, "Cooperative Representative", "Agronomist",
            "VG-CERT-001", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), version: version).Value;
        var lifecycleStage = baseline.AddLifecycleStage(10, "Productive tree").Value;
        var seasonalStage1 = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
        CareAction recAction = null!;
        CareAction oneTimeAction = null!;
        if (includeInitialActions)
        {
            recAction = seasonalStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;
            oneTimeAction = seasonalStage1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Before bloom").Value;
        }

        var seasonalStage2 = lifecycleStage.AddSeasonalStage(20, "Fruit development").Value;
        seasonalStage2.AddCareAction("Weeding", CareActionRecurrence.Recurring, 14, null);

        return (baseline, lifecycleStage, seasonalStage1, seasonalStage2, recAction, oneTimeAction);
    }

    private static CropSeason CreateSeededCropSeason(
        Zone zone,
        VarietyLifecycle baseline,
        LifecycleStage lifecycleStage,
        SeasonalStage initialSeasonalStage,
        DateOnly? startDate = null,
        DateOnly? endDate = null)
    {
        var season = CropSeason.Create(
            zone.Id,
            baseline.VarietyId,
            lifecycleStage.Id,
            baseline.Id,
            initialSeasonalStage.Id,
            "Spring Mango Season 2026",
            startDate ?? new DateOnly(2026, 11, 15),
            endDate,
            baseline,
            zone).Value;

        SetRowVersion(season, _validRowVersionBytes);
        return season;
    }

    // =========================================================================
    // Sealed internal test doubles
    // =========================================================================

    private sealed class RecordingVarietyLifecycleQueries : IVarietyLifecycleQueries
    {
        public VarietyLifecycleDetailResponse? DetailByIdResult { get; set; }
        public VarietyLifecycleDetailResponse? CurrentByVarietyResult { get; set; }
        public PaginatedList<VarietyLifecycleSummaryResponse>? PagedSummaryResult { get; set; }
        public IReadOnlyList<VarietyLifecycleVersionResponse>? VersionsResult { get; set; }

        public Guid LastDetailOwnerId { get; private set; }
        public Guid LastDetailId { get; private set; }
        public Guid LastByVarietyOwnerId { get; private set; }
        public Guid LastByVarietyId { get; private set; }
        public Guid LastPagedOwnerId { get; private set; }
        public Guid? LastPagedVarietyId { get; private set; }
        public int LastPagedPageNumber { get; private set; }
        public int LastPagedPageSize { get; private set; }
        public Guid LastVersionsOwnerId { get; private set; }
        public Guid LastVersionsId { get; private set; }

        public Task<VarietyLifecycleDetailResponse?> GetDetailByIdAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid id, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastDetailOwnerId = actorUserId;
            LastDetailId = id;
            return Task.FromResult(DetailByIdResult);
        }

        public Task<Result<VarietyLifecycleDetailResponse>> GetCurrentByVarietyAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid varietyId, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastByVarietyOwnerId = actorUserId;
            LastByVarietyId = varietyId;
            return Task.FromResult(CurrentByVarietyResult is { } current
                ? Result.Success(current) : Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(varietyId)));
        }

        public Task<Result<PaginatedList<VarietyLifecycleSummaryResponse>>> GetPagedSummaryAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid? varietyId, ProtocolLifecycleStatus? status,
            int pageNumber, int pageSize, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastPagedOwnerId = actorUserId;
            LastPagedVarietyId = varietyId;
            LastPagedPageNumber = pageNumber;
            LastPagedPageSize = pageSize;
            return Task.FromResult(Result.Success(PagedSummaryResult ?? new PaginatedList<VarietyLifecycleSummaryResponse>([], 0, pageNumber, pageSize)));
        }

        public Task<IReadOnlyList<VarietyLifecycleVersionResponse>?> GetVersionsByLifecycleIdAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid id, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastVersionsOwnerId = actorUserId;
            LastVersionsId = id;
            return Task.FromResult(VersionsResult);
        }

        public Task<PaginatedList<ProtocolExceptionItemResponse>> GetProtocolExceptionsPagedAsync(
            CarePlanAdjustmentApprovalStatus? approvalStatus, Guid? varietyId, Guid? memberOrchardId,
            int pageNumber, int pageSize, CancellationToken ct = default)
        {
            return Task.FromResult(new PaginatedList<ProtocolExceptionItemResponse>([], 0, pageNumber, pageSize));
        }
    }

    private sealed class FakeCropSeasonRepository : ICropSeasonRepository
    {
        public List<CropSeason> CropSeasons { get; } = [];
        public List<(CropSeason Season, SeasonalCarePlan Plan, IReadOnlyList<CropSeasonStage> NewStages)> TrackedCarePlans { get; } = [];
        public byte[]? LastOriginalRowVersion { get; private set; }
        public bool HasActiveSeasonResult { get; set; }

        public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            LastOriginalRowVersion = originalRowVersion.ToArray();
            return Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));
        }

        public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.ZoneId == zoneId && x.VarietyId == varietyId && x.Status == CropSeasonStatus.Active));

        public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActiveSeasonResult);

        public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
        {
            CropSeasons.Add(cropSeason);
            return Task.CompletedTask;
        }

        public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages) =>
            TrackedCarePlans.Add((season, plan, newStages));
    }

    private sealed class RecordingCropSeasonQueries : ICropSeasonQueries
    {
        public bool HasActivePlantsResult { get; set; } = true;
        public CropSeasonDetailResponse? DetailResponse { get; set; }
        public PaginatedList<CropSeasonSummaryResponse>? PagedResponse { get; set; }

        public Guid LastGetByIdCropSeasonId { get; private set; }
        public Guid LastGetByIdOwnerId { get; private set; }
        public int GetPagedCallCount { get; private set; }
        public GetCropSeasonsPagedQuery? LastPagedQuery { get; private set; }
        public Guid LastPagedOwnerId { get; private set; }

        public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
        {
            LastGetByIdCropSeasonId = id;
            LastGetByIdOwnerId = ownerId;
            return Task.FromResult(DetailResponse);
        }

        public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(
            GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default)
        {
            GetPagedCallCount++;
            LastPagedQuery = query;
            LastPagedOwnerId = ownerId;
            return Task.FromResult(PagedResponse ?? new PaginatedList<CropSeasonSummaryResponse>([], 0, query.PageNumber, query.PageSize));
        }

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActivePlantsResult);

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
