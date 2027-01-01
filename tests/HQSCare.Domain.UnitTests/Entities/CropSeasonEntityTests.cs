using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CropSeasonEntityTests
{
    private static readonly DateOnly _today = new(2026, 10, 23);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static (VarietyLifecycle baseline, LifecycleStage lStage, SeasonalStage sStage1, SeasonalStage sStage2, CareAction recAction, CareAction oneTimeAction) CreateTestBaseline(Guid orchardId, Guid varietyId)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var recAction = sStage1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null).Value;
        var oneTimeAction = sStage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch").Value;

        var sStage2 = lStage.AddSeasonalStage(20, "Đậu trái").Value;
        sStage2.AddCareAction("Bón NPK", CareActionRecurrence.Recurring, 14, null);

        return (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction);
    }

    private static CropSeason CreateValidTestSeason(
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        VarietyLifecycle? baseline = null,
        Zone? zone = null,
        Guid? seasonalStageId = null)
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseLc = baseline;
        LifecycleStage lStage;
        SeasonalStage sStage1;

        if (baseLc == null)
        {
            var tuple = CreateTestBaseline(orchardId, varietyId);
            baseLc = tuple.baseline;
            lStage = tuple.lStage;
            sStage1 = tuple.sStage1;
        }
        else
        {
            lStage = baseLc.Stages.First();
            sStage1 = seasonalStageId.HasValue
                ? lStage.SeasonalStages.First(s => s.Id == seasonalStageId.Value)
                : lStage.SeasonalStages.First();
            varietyId = baseLc.VarietyId;
        }

        var zn = zone ?? Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        return CropSeason.Create(
            zn.Id,
            varietyId,
            lStage.Id,
            baseLc.Id,
            sStage1.Id,
            "Mùa vụ Sầu riêng 2026-2027",
            startDate ?? _today,
            endDate,
            baselineLifecycle: baseLc,
            zone: zn).Value;
    }

    [Test]
    public void Create_WithValidParameters_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ Sầu riêng 2026-2027",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.ZoneId, Is.EqualTo(zone.Id));
        Assert.That(result.Value.VarietyId, Is.EqualTo(varietyId));
        Assert.That(result.Value.CurrentLifecycleStageId, Is.EqualTo(lStage.Id));
        Assert.That(result.Value.BaselineLifecycleId, Is.EqualTo(baseline.Id));
        Assert.That(result.Value.InitialSeasonalStageId, Is.EqualTo(sStage1.Id));
        Assert.That(result.Value.SeasonName, Is.EqualTo("Mùa vụ Sầu riêng 2026-2027"));
        Assert.That(result.Value.StartDate, Is.EqualTo(_today));
        Assert.That(result.Value.EndDate, Is.Null);
        Assert.That(result.Value.Status, Is.EqualTo(CropSeasonStatus.Active));
    }

    [Test]
    public void Create_WithoutBaselineLifecycle_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Mùa vụ",
            _today,
            baselineLifecycle: null,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.BaselineLifecycleRequired"));
    }

    [Test]
    public void Create_WithoutZone_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);

        var result = CropSeason.Create(
            Guid.NewGuid(),
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.ZoneRequired"));
    }

    [Test]
    public void Create_WithEmptySeasonName_ShouldReturnSeasonNameRequiredError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "   ",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.SeasonNameRequired));
    }

    [Test]
    public void Create_WithEndDateBeforeStartDate_ShouldReturnInvalidDatesError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            endDate: _today.AddDays(-1),
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
    }

    [Test]
    public void Create_WithBaseline_WhenVarietyMatchesAndStageBelongsToBaseline_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);

        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.BaselineLifecycle, Is.SameAs(baseline));
        Assert.That(result.Value.Zone, Is.SameAs(zone));
    }

    [Test]
    public void Create_WithBaseline_WhenVarietyMismatch_ShouldReturnVarietyMismatchError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var differentVarietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zone.Id,
            differentVarietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.VarietyMismatch"));
    }

    [Test]
    public void Create_WithBaseline_WhenLifecycleStageNotFoundInBaseline_ShouldReturnLifecycleStageNotFound()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, _, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var foreignLifecycleStageId = Guid.NewGuid();

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            foreignLifecycleStageId,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.LifecycleStageNotFound"));
    }

    [Test]
    public void Create_WithBaseline_WhenInitialSeasonalStageMismatch_ShouldReturnInitialSeasonalStageMismatch()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, _, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var foreignSeasonalStageId = Guid.NewGuid();

        var result = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            foreignSeasonalStageId,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));
    }

    [Test]
    public void Create_WithCooperativeBaseline_ShouldAllowSharedUsage_AndRejectDraftProtocol()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baselineA, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardA, varietyId);

        var zoneB = Zone.Create(orchardB, "Khu B", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var result = CropSeason.Create(
            zoneB.Id,
            varietyId,
            lStage.Id,
            baselineA.Id,
            sStage1.Id,
            "Mùa vụ Hợp tác xã",
            _today,
            baselineLifecycle: baselineA,
            zone: zoneB);

        Assert.That(result.IsSuccess, Is.True);

        var draft = VarietyLifecycle.CreateDraft(
            varietyId,
            "VG-DRAFT",
            "Draft Protocol",
            _today).Value;
        var dlStage = draft.AddLifecycleStage(1, "Kinh doanh").Value;
        var dsStage = dlStage.AddSeasonalStage(1, "Ra hoa").Value;

        var draftResult = CropSeason.Create(
            zoneB.Id,
            varietyId,
            dlStage.Id,
            draft.Id,
            dsStage.Id,
            "Mùa vụ Draft",
            _today,
            baselineLifecycle: draft,
            zone: zoneB);

        Assert.That(draftResult.IsFailure, Is.True);
        Assert.That(draftResult.Error, Is.EqualTo(CropSeasonErrors.ProtocolNotPublished));
    }

    [Test]
    public void AddStage_WithZeroOrNegativeStageOrder_ShouldReturnInvalidStageOrder()
    {
        var season = CreateValidTestSeason();

        var zeroResult = season.AddStage(Guid.NewGuid(), 0, "Stage 0", _today.AddDays(30));
        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidStageOrder));

        var negResult = season.AddStage(Guid.NewGuid(), -1, "Stage -1", _today.AddDays(30));
        Assert.That(negResult.IsFailure, Is.True);
        Assert.That(negResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidStageOrder));
    }

    [Test]
    public void AddStage_WithDuplicateStageOrder_ShouldReturnDuplicateStageOrder()
    {
        var season = CreateValidTestSeason();

        var first = season.AddStage(Guid.NewGuid(), 10, "Stage 10", _today.AddDays(30));
        Assert.That(first.IsSuccess, Is.True);

        var duplicate = season.AddStage(Guid.NewGuid(), 10, "Stage 10 Duplicate", _today.AddDays(60));
        Assert.That(duplicate.IsFailure, Is.True);
        Assert.That(duplicate.Error, Is.EqualTo(VarietyLifecycleErrors.DuplicateStageOrder));
    }

    [Test]
    public void AddStage_WithSpacedStageOrders_ShouldSucceed()
    {
        var season = CreateValidTestSeason();

        var s10 = season.AddStage(Guid.NewGuid(), 10, "Stage 10", _today.AddDays(30));
        var s20 = season.AddStage(Guid.NewGuid(), 20, "Stage 20", _today.AddDays(60));
        var s30 = season.AddStage(Guid.NewGuid(), 30, "Stage 30", _today.AddDays(90));

        Assert.That(s10.IsSuccess, Is.True);
        Assert.That(s20.IsSuccess, Is.True);
        Assert.That(s30.IsSuccess, Is.True);
        Assert.That(season.Stages, Has.Count.EqualTo(3));
    }

    [Test]
    public void ActivateInitialStage_WithMatchingSeasonalStage_ShouldActivate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.AddStage(sStage1.Id, 1, "Giai đoạn ra hoa", _today.AddDays(45));
        season.AddStage(sStage2.Id, 2, "Giai đoạn đậu trái", _today.AddDays(90));

        var activateResult = season.ActivateInitialStage(sStage1.Id, _today);

        Assert.That(activateResult.IsSuccess, Is.True);
        Assert.That(activateResult.Value.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(activateResult.Value.StartDate, Is.EqualTo(_today));
    }

    [Test]
    public void ActivateInitialStage_WithDifferentStageId_ShouldReturnInitialSeasonalStageMismatchError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.AddStage(sStage2.Id, 1, "Giai đoạn khác", _today.AddDays(45));

        var activateResult = season.ActivateInitialStage(sStage2.Id, _today);

        Assert.That(activateResult.IsFailure, Is.True);
        Assert.That(activateResult.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));
    }

    [Test]
    public void ActivateInitialStage_WithDifferentStartDate_ShouldReturnInvalidDates()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.AddStage(sStage1.Id, 1, "Giai đoạn ra hoa", _today.AddDays(45));

        var activateResult = season.ActivateInitialStage(sStage1.Id, _today.AddDays(5));

        Assert.That(activateResult.IsFailure, Is.True);
        Assert.That(activateResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
    }

    [Test]
    public void ActivateInitialStage_WhenStageAlreadyActive_ShouldReturnInvalidStageTransition()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.AddStage(sStage1.Id, 1, "Ra hoa", _today.AddDays(30));
        season.ActivateInitialStage(sStage1.Id, _today);

        // Re-activation attempt must be rejected
        var reActivateResult = season.ActivateInitialStage(sStage1.Id, _today);

        Assert.That(reActivateResult.IsFailure, Is.True);
        Assert.That(reActivateResult.Error, Is.EqualTo(CropSeasonErrors.InvalidStageTransition));
    }

    [Test]
    public void ApplyCarePlan_FromBaseline_ShouldCopyStagesAndActivateInitialStageAndGenerateExpectedCares()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var oneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        };

        var planResult = season.ApplyCarePlan(baseline, _today, oneTimeDates);

        Assert.That(planResult.IsSuccess, Is.True);
        Assert.That(season.CarePlan, Is.Not.Null);
        Assert.That(season.CarePlan!.AppliedLifecycleVersion, Is.EqualTo(baseline.Version));

        // Verify stage copying
        Assert.That(season.Stages, Has.Count.EqualTo(2));

        var activeStage = season.Stages.FirstOrDefault(s => s.SeasonalStageId == sStage1.Id);
        Assert.That(activeStage, Is.Not.Null);
        Assert.That(activeStage!.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(activeStage.StartDate, Is.EqualTo(_today));

        var pendingStage = season.Stages.FirstOrDefault(s => s.SeasonalStageId == sStage2.Id);
        Assert.That(pendingStage, Is.Not.Null);
        Assert.That(pendingStage!.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
        Assert.That(pendingStage.StartDate, Is.Null);

        // Verify ExpectedCare scheduling (Q1: ExpectedDate = StartDate, Q4: OneTime manual date)
        Assert.That(activeStage.ExpectedCares, Has.Count.EqualTo(2));

        var recExpected = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == recAction.Id);
        Assert.That(recExpected, Is.Not.Null);
        Assert.That(recExpected!.ExpectedDate, Is.EqualTo(_today)); // Q1

        var oneTimeExpected = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == oneTimeAction.Id);
        Assert.That(oneTimeExpected, Is.Not.Null);
        Assert.That(oneTimeExpected!.ExpectedDate, Is.EqualTo(_today.AddDays(20))); // Q4
    }

    [TestCase(-29, false)]
    [TestCase(-30, true)]
    public void Rf28_ApplyCarePlan_ValidatesDefaultReviewDateBeforeAddingStages(int offset, bool succeeds)
    {
        var startDate = DateOnly.MaxValue.AddDays(offset);
        var (baseline, _, _, _, _, action) = CreateTestBaseline(Guid.NewGuid(), Guid.NewGuid());
        var season = CreateValidTestSeason(startDate, baseline: baseline);
        var plan = season.ApplyCarePlan(baseline, startDate, new Dictionary<Guid, DateOnly> { [action.Id] = startDate });
        Assert.That(plan.IsSuccess, Is.EqualTo(succeeds));
        if (succeeds)
        {
            Assert.That(season.Stages.Select(stage => stage.ExpectedReviewDate), Is.All.EqualTo(DateOnly.MaxValue));
            return;
        }

        Assert.Multiple(() =>
        {
            Assert.That(plan.Error.Code, Is.EqualTo("CropSeason.CarePlanDateOutOfRange"));
            Assert.That(season.CarePlan, Is.Null);
            Assert.That(season.Stages, Is.Empty);
        });
    }

    [Test]
    public void ApplyCarePlan_WhenOneTimeActionMissingDate_ShouldReturnOneTimeExpectedDateRequired()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        // Apply without one-time dates
        var planResult = season.ApplyCarePlan(baseline, _today, oneTimeDates: null);

        Assert.That(planResult.IsFailure, Is.True);
        Assert.That(planResult.Error, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired));
        // Verify failure atomicity (no stages copied, no care plan created)
        Assert.That(season.CarePlan, Is.Null);
        Assert.That(season.Stages, Is.Empty);
    }

    [Test]
    public void ApplyCarePlan_WhenPlanAlreadyApplied_ShouldReturnCarePlanAlreadyAppliedError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var oneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        };

        season.ApplyCarePlan(baseline, _today, oneTimeDates);
        var secondPlanResult = season.ApplyCarePlan(baseline, _today, oneTimeDates);

        Assert.That(secondPlanResult.IsFailure, Is.True);
        Assert.That(secondPlanResult.Error, Is.EqualTo(CropSeasonErrors.CarePlanAlreadyApplied));
    }

    [Test]
    public void AdjustCarePlan_Q2_RecalculatesFromVerifiedDatePlusInterval()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var verifiedDate = _today.AddDays(5);
        var effectiveDate = _today.AddDays(8);
        var newInterval = 10;

        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 10 ngày do thời tiết thuận lợi",
            reason: "Thời tiết thuận lợi điều chỉnh chu kỳ",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: effectiveDate);

        Assert.That(adjustResult.IsSuccess, Is.True);
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Q2: Anchored on VerifiedDate + chu kỳ mới = 5 + 10 = 15
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
    }

    [Test]
    public void AdjustCarePlan_Q2a_RetainsInitialStartDateWhenNoPriorVerification()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var effectiveDate = _today.AddDays(3);
        var newInterval = 5;

        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 5 ngày",
            reason: "Thời tiết thay đổi",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: null,
            asOfDate: effectiveDate);

        Assert.That(adjustResult.IsSuccess, Is.True);
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Q2a: Retains initial start date
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today));
    }

    [Test]
    public void AdjustCarePlan_Q2b_PreservesRecalculatedDatePrecedingEffectiveDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var verifiedDate = _today.AddDays(2);
        var newInterval = 3; // recalculated = 2 + 3 = 5
        var effectiveDate = _today.AddDays(10); // effectiveDate is 10 > 5

        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 3 ngày",
            reason: "Sâu bệnh bùng phát",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: effectiveDate);

        Assert.That(adjustResult.IsSuccess, Is.True);
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Q2b: Preserved verbatim at 5, NOT clamped to effectiveDate (10)
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
    }

    [Test]
    public void AdjustCarePlan_PriorToEffectiveDate_ShouldRecordAdjustmentWithoutMutatingActiveSchedule_AndApplyWhenReachingEffectiveDateOnSameAdjustment()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var verifiedDate = _today.AddDays(2);
        var newInterval = 3; // would recalculate to 2 + 3 = 5
        var effectiveDate = _today.AddDays(10); // in future

        // 1. Recorded at Today (prior to effectiveDate)
        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 3 ngày",
            reason: "Kế hoạch tương lai",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: _today); // evaluated prior to effectiveDate

        Assert.That(adjustResult.IsSuccess, Is.True);
        var adjustment = adjustResult.Value;
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Active schedule remains untouched prior to effectiveDate
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today));
        Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(1));

        // 2. Evaluated at Today+5 (still prior to effectiveDate) via Domain evaluation path on the same season/adjustment
        var preEvalResult = season.ApplyEffectiveAdjustments(_today.AddDays(5));
        Assert.That(preEvalResult.IsSuccess, Is.True);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today)); // Still unchanged
        Assert.That(season.CarePlan.Adjustments, Has.Count.EqualTo(1)); // No duplicate adjustment created

        // 3. Evaluated at effectiveDate (Today+10) on the SAME single adjustment record
        var evalResult = season.ApplyEffectiveAdjustments(effectiveDate);
        Assert.That(evalResult.IsSuccess, Is.True);

        // Schedule is now applied from the stored adjustment record; Q2b preserves Today+5 verbatim
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
        Assert.That(season.CarePlan.Adjustments, Has.Count.EqualTo(1)); // Confirmed: still single record, no duplicates!
        Assert.That(season.CarePlan.Adjustments.First().Id, Is.EqualTo(adjustment.Id));
    }

    [Test]
    public void AdjustCarePlan_WithoutAsOfDate_ShouldRecordAdjustmentWithoutMutatingActiveSchedule_AndApplyWhenEvaluatedAtEffectiveDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var verifiedDate = _today.AddDays(2);
        var newInterval = 3;
        var effectiveDate = _today.AddDays(10);

        // Omit asOfDate - must record adjustment but NOT mutate active schedule early
        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 3 ngày",
            reason: "Điều chỉnh chu kỳ giữa vụ",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate); // asOfDate omitted

        Assert.That(adjustResult.IsSuccess, Is.True);
        var adjustment = adjustResult.Value;
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Schedule remains at pre-adjustment date (Today), not mutated early
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today));
        Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(1));

        // When evaluated at effectiveDate, schedule is updated on the SAME adjustment without duplicates
        var applyResult = season.ApplyEffectiveAdjustment(adjustment.Id, asOfDate: effectiveDate);
        Assert.That(applyResult.IsSuccess, Is.True);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
        Assert.That(season.CarePlan.Adjustments, Has.Count.EqualTo(1));
    }

    [Test]
    public void ApplyEffectiveAdjustments_AfterStageTransition_ShouldNotGenerateExpectedCareForClosedStageActionInActiveStage()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, recAction1, oneTimeAction1) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var oneTimeAction2 = sStage2.AddCareAction("Bao trái giai đoạn 2", CareActionRecurrence.OneTime, null, "Trái non").Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction1.Id] = _today.AddDays(20)
        });

        // Add adjustment for recAction1 in stage1, effective at Today.AddDays(10)
        var newInterval = 3;
        var verifiedDate = _today.AddDays(2);
        var effectiveDate = _today.AddDays(10);

        var adjustResult = season.AdjustCarePlan(
            recAction1.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 3 ngày",
            reason: "Điều chỉnh chu kỳ stage 1",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: effectiveDate); // applied in stage 1

        Assert.That(adjustResult.IsSuccess, Is.True);
        Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(1));

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        // Transition from stage1 to stage2 at Today.AddDays(30)
        var transitionDate = _today.AddDays(30);
        var stage2OneTimeDate = transitionDate.AddDays(15);

        var transitionResult = season.ReviewStageTransition(
            stage1.Id,
            transitionDate,
            observations: "Hoàn tất giai đoạn 1, chuyển giai đoạn 2",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [oneTimeAction2.Id] = stage2OneTimeDate
            },
            baselineLifecycle: baseline);

        Assert.That(transitionResult.IsSuccess, Is.True);
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));

        var recAction2 = sStage2.CareActions.First(a => a.Recurrence == CareActionRecurrence.Recurring);

        // Before bulk evaluation: stage2 has exactly 2 valid actions (recurring from baseline and one-time added)
        Assert.That(stage2.ExpectedCares, Has.Count.EqualTo(2));
        var stage2RecExpected = stage2.ExpectedCares.First(e => e.CareActionId == recAction2.Id);
        var stage2OneTimeExpected = stage2.ExpectedCares.First(e => e.CareActionId == oneTimeAction2.Id);
        Assert.That(stage2RecExpected.ExpectedDate, Is.EqualTo(transitionDate));
        Assert.That(stage2OneTimeExpected.ExpectedDate, Is.EqualTo(stage2OneTimeDate));

        // Call bulk evaluation on active stage2 at a later date (e.g. Today.AddDays(35))
        var bulkEvalResult = season.ApplyEffectiveAdjustments(asOfDate: _today.AddDays(35));
        Assert.That(bulkEvalResult.IsSuccess, Is.True);

        // Verification E2:
        // 1. stage2 (active) MUST NOT contain recAction1 from closed stage1!
        Assert.That(stage2.ExpectedCares, Has.Count.EqualTo(2));
        Assert.That(stage2.ExpectedCares.Any(e => e.CareActionId == recAction1.Id), Is.False);
        Assert.That(stage2.ExpectedCares.First(e => e.CareActionId == recAction2.Id).ExpectedDate, Is.EqualTo(transitionDate));
        Assert.That(stage2.ExpectedCares.First(e => e.CareActionId == oneTimeAction2.Id).ExpectedDate, Is.EqualTo(stage2OneTimeDate));

        // 2. stage1 (closed) preserves its history and its own ExpectedCares
        Assert.That(stage1.ExpectedCares, Has.Count.EqualTo(2));
        Assert.That(stage1.ExpectedCares.First(e => e.CareActionId == recAction1.Id).ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
        Assert.That(stage1.ExpectedCares.First(e => e.CareActionId == oneTimeAction1.Id).ExpectedDate, Is.EqualTo(_today.AddDays(20)));

        // 3. Adjustments count on care plan remains unchanged with same ID
        Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(1));
        Assert.That(season.CarePlan.Adjustments.First().Id, Is.EqualTo(adjustResult.Value.Id));
    }

    [Test]
    public void ApplyEffectiveAdjustment_ById_ShouldApplyOnlyWhenReachingEffectiveDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var verifiedDate = _today.AddDays(3);
        var newInterval = 4;
        var effectiveDate = _today.AddDays(8);

        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Chu kỳ 7 ngày",
            adjustedRule: "Chu kỳ 4 ngày",
            reason: "Điều chỉnh có hiệu lực sau",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: _today); // Not effective yet

        Assert.That(adjustResult.IsSuccess, Is.True);
        var adjustment = adjustResult.Value;
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);

        // Before effective date: no change
        var preResult = season.ApplyEffectiveAdjustment(adjustment.Id, _today.AddDays(4));
        Assert.That(preResult.IsSuccess, Is.True);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today));

        // On effective date: schedule updated
        var postResult = season.ApplyEffectiveAdjustment(adjustment.Id, effectiveDate);
        Assert.That(postResult.IsSuccess, Is.True);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
    }

    [Test]
    public void AdjustCarePlan_WithNonExistentAction_ShouldReturnCareActionNotFound()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var randomActionId = Guid.NewGuid();
        var adjustResult = season.AdjustCarePlan(
            randomActionId,
            "Original",
            "Adjusted",
            reason: "Lý do hợp lệ",
            effectiveDate: _today.AddDays(5));

        Assert.That(adjustResult.IsFailure, Is.True);
        Assert.That(adjustResult.Error, Is.EqualTo(CropSeasonErrors.CareActionNotFound));
    }

    [Test]
    public void AdjustCarePlan_WithEmptyReason_ShouldReturnAdjustmentReasonRequiredError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            "Original",
            "Adjusted",
            reason: "   ",
            effectiveDate: _today.AddDays(5));

        Assert.That(adjustResult.IsFailure, Is.True);
        Assert.That(adjustResult.Error, Is.EqualTo(CropSeasonErrors.AdjustmentReasonRequired));
    }

    [Test]
    public void ReviewStageTransition_KeepDecision_WithValidReasonAndFutureDate_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });
        Assert.That(planResult.IsSuccess, Is.True);

        var stage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);

        var reviewDate = _today.AddDays(25);
        var nextReviewDate = _today.AddDays(35);

        var reviewResult = season.ReviewStageTransition(
            stage.Id,
            reviewDate,
            observations: "Hoa chưa nở rộ đều do mưa trái mùa",
            decision: StageReviewDecision.Keep,
            reason: "Kéo dài giai đoạn thêm 10 ngày để hoa nở tập trung",
            nextReviewDate: nextReviewDate,
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsSuccess, Is.True);
        Assert.That(stage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage.Reviews, Has.Count.EqualTo(1));
        Assert.That(stage.Reviews.First().Decision, Is.EqualTo(StageReviewDecision.Keep));
    }

    [Test]
    public void ReviewStageTransition_KeepDecision_WithoutReasonOrNextReviewDate_ShouldReturnKeepReviewRequiresReasonAndNextDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });
        Assert.That(planResult.IsSuccess, Is.True);

        var stage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);

        var reviewResult = season.ReviewStageTransition(
            stage.Id,
            _today.AddDays(25),
            observations: "Quan sát thực địa",
            decision: StageReviewDecision.Keep,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.KeepReviewRequiresReasonAndNextDate));
    }

    [Test]
    public void ReviewStageTransition_TransitionDecision_WithUnfinishedTasks_ShouldReturnUnfinishedTasksRemain()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });
        Assert.That(planResult.IsSuccess, Is.True);

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        var reviewResult = season.ReviewStageTransition(
            stage1.Id,
            _today.AddDays(30),
            observations: "Đã hoàn thành cơ bản nhưng còn task dở",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: false);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.UnfinishedTasksRemain));
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
    }

    [Test]
    public void ReviewStageTransition_TransitionDecision_WithAllTasksFinished_ShouldCloseCurrentAndActivateNext_AndGenerateExpectedCare()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var oneTimeAction2 = sStage2.AddCareAction("Bao trái", CareActionRecurrence.OneTime, null, "Trái non").Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        var transitionDate = _today.AddDays(30);
        var stage2OneTimeDate = transitionDate.AddDays(15);

        var reviewResult = season.ReviewStageTransition(
            stage1.Id,
            transitionDate,
            observations: "Tỷ lệ đậu trái đạt > 85%, đủ điều kiện chuyển pha",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [oneTimeAction2.Id] = stage2OneTimeDate
            },
            baselineLifecycle: baseline);

        Assert.That(reviewResult.IsSuccess, Is.True);
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
        Assert.That(stage1.EndDate, Is.EqualTo(transitionDate));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.StartDate, Is.EqualTo(transitionDate));

        // Verify generated ExpectedCare for stage 2 (Q1/Q3 for recurring, Q4 for one-time)
        Assert.That(stage2.ExpectedCares, Has.Count.EqualTo(2));
        var stage2RecExpected = stage2.ExpectedCares.First(e => e.CareActionId != oneTimeAction2.Id);
        Assert.That(stage2RecExpected.ExpectedDate, Is.EqualTo(transitionDate));
        var stage2OneTimeExpected = stage2.ExpectedCares.First(e => e.CareActionId == oneTimeAction2.Id);
        Assert.That(stage2OneTimeExpected.ExpectedDate, Is.EqualTo(stage2OneTimeDate));
    }

    [Test]
    public void ReviewStageTransition_TransitionDecision_WithoutBaseline_ShouldFailClosedAndNotMutate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });
        Assert.That(planResult.IsSuccess, Is.True);

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        // Force season's BaselineLifecycle to null to test fail-closed
        typeof(CropSeason)
            .GetProperty(nameof(CropSeason.BaselineLifecycle))!
            .SetValue(season, null);

        var reviewResult = season.ReviewStageTransition(
            stage1.Id,
            _today.AddDays(30),
            observations: "Chuyển pha",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: null);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error.Code, Is.EqualTo("CropSeason.BaselineLifecycleRequired"));
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
    }

    [Test]
    public void ReviewStageTransition_TransitionDecision_WithMissingOneTimeDate_ShouldFailClosedAndNotMutate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        sStage2.AddCareAction("Bao trái", CareActionRecurrence.OneTime, null, "Trái non");

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        var reviewResult = season.ReviewStageTransition(
            stage1.Id,
            _today.AddDays(30),
            observations: "Thiếu ngày one-time",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            nextStageOneTimeDates: null,
            baselineLifecycle: baseline);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired));
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
    }

    [Test]
    public void ReviewStageTransition_WhenCurrentStageIsNotActive_ShouldReturnInvalidStageTransitionAndNotMutate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var sStage2 = lStage.AddSeasonalStage(20, "Đậu trái").Value;
        var sStage3 = lStage.AddSeasonalStage(30, "Nuôi trái").Value;

        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today);
        Assert.That(planResult.IsSuccess, Is.True);

        var stage1 = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var stage2 = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);
        var stage3 = season.Stages.First(s => s.SeasonalStageId == sStage3.Id);

        // Verify initial state: 10 Active, 20 NotStarted, 30 NotStarted
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
        Assert.That(stage3.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));

        // Attempting to transition stage2 (NotStarted) while stage1 is Active must be rejected
        var reviewResult = season.ReviewStageTransition(
            stage2.Id,
            _today.AddDays(25),
            observations: "Sai quy trình",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.InvalidStageTransition));

        // State remains atomic and unchanged
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
        Assert.That(stage3.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
    }

    [Test]
    public void ReviewStageTransition_WithReviewDateBeforeStartDate_ShouldReturnInvalidDates()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;

        var planResult = season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });
        Assert.That(planResult.IsSuccess, Is.True);

        var stage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);

        var reviewResult = season.ReviewStageTransition(
            stage.Id,
            _today.AddDays(-5), // Date before StartDate
            observations: "Ngày sớm hơn bắt đầu",
            decision: StageReviewDecision.Keep,
            reason: "Kéo dài",
            nextReviewDate: _today.AddDays(10),
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
    }

    [Test]
    public void CloseSeason_WhenAllTasksFinished_ShouldCloseSeason()
    {
        var season = CreateValidTestSeason();

        var closeDate = _today.AddDays(180);
        var result = season.CloseSeason(closeDate, allTasksFinishedOrCancelled: true);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed));
        Assert.That(season.EndDate, Is.EqualTo(closeDate));
    }

    [Test]
    public void CloseSeason_WhenUnfinishedTasksRemain_ShouldReturnUnfinishedTasksRemain()
    {
        var season = CreateValidTestSeason();

        var result = season.CloseSeason(_today.AddDays(180), allTasksFinishedOrCancelled: false);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.UnfinishedTasksRemain));
    }

    [Test]
    public void AddStage_WithEmptyStageName_ShouldReturnStageNameRequired()
    {
        var season = CreateValidTestSeason();

        var result = season.AddStage(Guid.NewGuid(), 10, "   ", _today.AddDays(30));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.StageNameRequired));
    }

    [Test]
    public void AddStage_WithReviewDateOutsideSeasonDates_ShouldReturnInvalidDates()
    {
        var season = CreateValidTestSeason(endDate: _today.AddDays(100));

        // Date before StartDate
        var beforeResult = season.AddStage(Guid.NewGuid(), 10, "Giai đoạn sớm", _today.AddDays(-1));
        Assert.That(beforeResult.IsFailure, Is.True);
        Assert.That(beforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

        // Date after EndDate
        var afterResult = season.AddStage(Guid.NewGuid(), 20, "Giai đoạn muộn", _today.AddDays(120));
        Assert.That(afterResult.IsFailure, Is.True);
        Assert.That(afterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
    }

    [Test]
    public void ActivateInitialStage_WhenSeasonNotActive_ShouldReturnSeasonNotActive()
    {
        var season = CreateValidTestSeason();
        season.CloseSeason(_today.AddDays(180), allTasksFinishedOrCancelled: true);
        Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed));

        var result = season.ActivateInitialStage();

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
    }

    [Test]
    public void ActivateInitialStage_WhenAnotherStageAlreadyActive_ShouldReturnActiveStageAlreadyExists()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, _) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.AddStage(sStage1.Id, 1, "Pha 1", _today.AddDays(30));
        var stage2 = season.AddStage(sStage2.Id, 2, "Pha 2", _today.AddDays(60)).Value;

        // Force stage2 to Active status via reflection while stage1 remains NotStarted
        typeof(CropSeasonStage)
            .GetProperty(nameof(CropSeasonStage.Status))!
            .SetValue(stage2, CropSeasonStageStatus.Active);

        // Attempting to activate initial stage (stage1) when stage2 is already active
        var result = season.ActivateInitialStage(sStage1.Id, _today);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.ActiveStageAlreadyExists));
    }

    [Test]
    public void AdjustCarePlan_WhenSeasonNotActive_ShouldReturnSeasonNotActive()
    {
        var season = CreateValidTestSeason();
        season.CloseSeason(_today.AddDays(180), allTasksFinishedOrCancelled: true);

        var result = season.AdjustCarePlan(Guid.NewGuid(), "Rule1", "Rule2", "Reason", _today.AddDays(10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
    }

    [Test]
    public void AdjustCarePlan_WhenCarePlanNotApplied_ShouldReturnNoCarePlanValidationError()
    {
        var season = CreateValidTestSeason();
        Assert.That(season.CarePlan, Is.Null);

        var result = season.AdjustCarePlan(Guid.NewGuid(), "Rule1", "Rule2", "Reason", _today.AddDays(10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.NoCarePlan"));
    }

    [Test]
    public void AdjustCarePlan_WithEffectiveDateOutsideSeasonDates_ShouldReturnInvalidDates()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, recAction, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            endDate: _today.AddDays(100),
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });

        // Effective date before StartDate
        var beforeResult = season.AdjustCarePlan(
            recAction.Id,
            "Original",
            "Adjusted",
            reason: "Ly do hop le",
            effectiveDate: _today.AddDays(-5));
        Assert.That(beforeResult.IsFailure, Is.True);
        Assert.That(beforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

        // Effective date after EndDate
        var afterResult = season.AdjustCarePlan(
            recAction.Id,
            "Original",
            "Adjusted",
            reason: "Ly do hop le",
            effectiveDate: _today.AddDays(150));
        Assert.That(afterResult.IsFailure, Is.True);
        Assert.That(afterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
    }

    [Test]
    public void ActivateInitialStage_StageNotFound_ShouldFail()
    {
        var season = CreateValidTestSeason();
        Assert.That(season.Stages, Is.Empty);

        var result = season.ActivateInitialStage(season.InitialSeasonalStageId, season.StartDate);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.StageNotFound));
    }

    [Test]
    public void ApplyEffectiveAdjustment_WhenSeasonNotActive_ShouldFailSeasonInactive()
    {
        var season = CreateValidTestSeason();
        season.CloseSeason(_today.AddDays(180), allTasksFinishedOrCancelled: true);
        Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed));

        var result = season.ApplyEffectiveAdjustment(Guid.NewGuid(), _today.AddDays(10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
    }

    [Test]
    public void ApplyEffectiveAdjustment_WhenNoCarePlan_ShouldFailNoCarePlan()
    {
        var season = CreateValidTestSeason();
        Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
        Assert.That(season.CarePlan, Is.Null);

        var result = season.ApplyEffectiveAdjustment(Guid.NewGuid(), _today.AddDays(10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.NoCarePlan"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void ReviewStageTransition_ObservationsNullOrEmpty_ShouldFail(string? observations)
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });

        var stage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);

        var result = season.ReviewStageTransition(
            stage.Id,
            _today.AddDays(25),
            observations: observations!,
            decision: StageReviewDecision.Keep,
            reason: "Kéo dài giai đoạn",
            nextReviewDate: _today.AddDays(35),
            allTasksFinishedOrCancelled: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.ObservationsRequired));
        Assert.That(stage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
    }

    [Test]
    public void ReviewStageTransition_KeepActionWithNextReviewPastEndDate_ShouldFail()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTestBaseline(orchardId, varietyId);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var seasonEndDate = _today.AddDays(50);

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            endDate: seasonEndDate,
            baselineLifecycle: baseline,
            zone: zone).Value;

        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [oneTimeAction.Id] = _today.AddDays(20)
        });

        var stage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);

        var result = season.ReviewStageTransition(
            stage.Id,
            _today.AddDays(25),
            observations: "Quan sát thực địa",
            decision: StageReviewDecision.Keep,
            reason: "Kéo dài giai đoạn",
            nextReviewDate: _today.AddDays(60),
            allTasksFinishedOrCancelled: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        Assert.That(stage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
    }

    // UC-100, GBR-153.
    [Test]
    public void SetExpectedYield_KeepsWhatItWasBasedOnAndClearsTogether()
    {
        var season = CreateValidTestSeason();
        var from = season.StartDate.AddDays(30);
        Assert.That(season.SetExpectedYield(YieldOutlook.More, 3_200m, from, from.AddDays(20)).IsSuccess, Is.True);
        Assert.That((season.ExpectedYieldKg, season.YieldOutlook, season.PreviousYieldKg), Is.EqualTo((4_000m, YieldOutlook.More, 3_200m)));
        Assert.That(season.SetExpectedYield(null, null, null, null).IsSuccess, Is.True);
        Assert.That((season.ExpectedYieldKg, season.YieldOutlook, season.PreviousYieldKg, season.ExpectedHarvestFrom), Is.EqualTo(((decimal?)null, (YieldOutlook?)null, (decimal?)null, (DateOnly?)null)));
    }

    [Test]
    public void SetExpectedYield_PartOfTheAnswerOrAnImpossiblePeriod_IsRefused()
    {
        var season = CreateValidTestSeason();
        var from = season.StartDate.AddDays(30);
        Assert.Multiple(() =>
        {
            Assert.That(season.SetExpectedYield(YieldOutlook.Same, null, from, from).Error, Is.EqualTo(CropSeasonErrors.ExpectedYieldInvalid));
            Assert.That(season.SetExpectedYield(null, 100m, from, from).Error, Is.EqualTo(CropSeasonErrors.ExpectedYieldInvalid));
            Assert.That(season.SetExpectedYield(YieldOutlook.Same, 100.125m, from, from).Error, Is.EqualTo(CropSeasonErrors.ExpectedYieldInvalid));
            Assert.That(season.SetExpectedYield(YieldOutlook.Same, 100m, from, from.AddDays(-1)).Error, Is.EqualTo(CropSeasonErrors.ExpectedYieldInvalid));
            Assert.That(season.SetExpectedYield(YieldOutlook.Same, 100m, season.StartDate.AddDays(-1), from).Error, Is.EqualTo(CropSeasonErrors.ExpectedYieldInvalid));
            Assert.That(season.ExpectedYieldKg, Is.Null);
        });
    }
}
