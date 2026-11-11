using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OperationalExpenseEntityTests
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

    [Test]
    public void Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", polygon);

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            1500000.50m,
            ExpenseCategory.Transport,
            "  Thue xe tai cho phan bon ve vuon  ",
            relatedZoneId: zone.Id,
            relatedZone: zone);

        Assert.That(result.IsSuccess, Is.True);
        var expense = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(expense.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(expense.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(expense.ExpenseDate, Is.EqualTo(_today));
            Assert.That(expense.Amount, Is.EqualTo(1500000.50m));
            Assert.That(expense.Category, Is.EqualTo(ExpenseCategory.Transport));
            Assert.That(expense.Note, Is.EqualTo("Thue xe tai cho phan bon ve vuon"));
            Assert.That(expense.RelatedZoneId, Is.EqualTo(zone.Id));
            Assert.That(expense.RelatedCropSeasonId, Is.Null);
            Assert.That(expense.RelatedCareTaskId, Is.Null);
        });
    }

    [Test]
    public void Create_WithNonPositiveAmount_ShouldReturnInvalidAmountError()
    {
        var orchardId = Guid.NewGuid();

        var zeroResult = OperationalExpense.Create(
            orchardId,
            _today,
            amount: 0m,
            ExpenseCategory.Other);

        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(OperationalExpenseErrors.InvalidAmount));

        var negativeResult = OperationalExpense.Create(
            orchardId,
            _today,
            amount: -100000m,
            ExpenseCategory.Other);

        Assert.That(negativeResult.IsFailure, Is.True);
        Assert.That(negativeResult.Error, Is.EqualTo(OperationalExpenseErrors.InvalidAmount));
    }

    [Test]
    public void Create_WithInvalidCategory_ShouldReturnCategoryRequiredError()
    {
        var orchardId = Guid.NewGuid();

        var zeroCategoryResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            category: (ExpenseCategory)0);

        Assert.That(zeroCategoryResult.IsFailure, Is.True);
        Assert.That(zeroCategoryResult.Error, Is.EqualTo(OperationalExpenseErrors.CategoryRequired));

        var invalidCategoryResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            category: (ExpenseCategory)999);

        Assert.That(invalidCategoryResult.IsFailure, Is.True);
        Assert.That(invalidCategoryResult.Error, Is.EqualTo(OperationalExpenseErrors.CategoryRequired));
    }

    [Test]
    public void Create_WithRelatedCropSeasonId_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zone = Zone.Create(orchardId, "ZA01", "Khu A", polygon);
        var variety = Guid.NewGuid();
        var (baseline, lStage, sStage) = CreateTestBaseline(orchardId, variety);

        var season = CropSeason.Create(
            zone.Id,
            variety,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ Vườn A",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var seasonResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCropSeasonId: season.Id,
            relatedCropSeason: season);

        Assert.That(seasonResult.IsSuccess, Is.True);
        Assert.That(seasonResult.Value.RelatedCropSeasonId, Is.EqualTo(season.Id));
    }

    [Test]
    public void Create_WithRelatedCareTaskId_WithoutEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var taskId = Guid.NewGuid();

        var taskResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: taskId,
            relatedCareTask: null);

        Assert.That(taskResult.IsFailure, Is.True);
        Assert.That(taskResult.Error, Is.EqualTo(OperationalExpenseErrors.RelatedCareTaskRequired));
    }

    private static CareTask CreateValidCareTask(Guid orchardId)
    {
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage) = CreateTestBaseline(orchardId, varietyId);
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", polygon);
        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;
        var stageResult = season.AddStage(sStage.Id, 10, "Giai đoạn 1", _today.AddDays(30));
        Assert.That(stageResult.IsSuccess, Is.True);
        var stage = stageResult.Value;

        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);
        Assert.That(taskResult.IsSuccess, Is.True);
        return taskResult.Value;
    }

    [Test]
    public void Create_WithRelatedCareTaskId_WithMismatchedEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var careTask = CreateValidCareTask(orchardId);

        var taskResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: taskId,
            relatedCareTask: careTask);

        Assert.That(taskResult.IsFailure, Is.True);
        Assert.That(taskResult.Error, Is.EqualTo(OperationalExpenseErrors.CareTaskMismatch));
    }

    [Test]
    public void Create_WithRelatedCareTaskId_WithCrossOrchardEntity_ShouldFailClosed()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var careTaskB = CreateValidCareTask(orchardB);

        var taskResult = OperationalExpense.Create(
            orchardA,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: careTaskB.Id,
            relatedCareTask: careTaskB);

        Assert.That(taskResult.IsFailure, Is.True);
        Assert.That(taskResult.Error, Is.EqualTo(OperationalExpenseErrors.CrossOrchardCareTask));
    }

    [Test]
    public void Create_WithRelatedCareTaskId_WithSameOrchardEntity_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var careTask = CreateValidCareTask(orchardId);

        var taskResult = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: careTask.Id,
            relatedCareTask: careTask);

        Assert.That(taskResult.IsSuccess, Is.True);
        Assert.That(taskResult.Value.RelatedCareTaskId, Is.EqualTo(careTask.Id));
    }

    private static (VarietyLifecycle baseline, LifecycleStage lStage, SeasonalStage sStage) CreateTestBaseline(Guid orchardId, Guid varietyId)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        return (baseline, lStage, sStage);
    }

    [Test]
    public void Create_WithCrossOrchardCropSeason_ShouldReturnCrossOrchardExpenseError()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();

        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zoneB = Zone.Create(orchardB, "ZB01", "Khu B", polygon);
        var varietyB = Guid.NewGuid();
        var (baselineB, lStageB, sStageB) = CreateTestBaseline(orchardB, varietyB);

        var seasonB = CropSeason.Create(
            zoneB.Id,
            varietyB,
            lStageB.Id,
            baselineB.Id,
            sStageB.Id,
            "Mùa vụ Vườn B",
            _today,
            baselineLifecycle: baselineB,
            zone: zoneB).Value;

        var expenseResult = OperationalExpense.Create(
            orchardA,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí chở vật tư",
            relatedCropSeasonId: seasonB.Id,
            relatedCropSeason: seasonB);

        Assert.That(expenseResult.IsFailure, Is.True);
        Assert.That(expenseResult.Error, Is.EqualTo(CropSeasonErrors.CrossOrchardExpense));
    }

    [Test]
    public void Create_WithSameOrchardCropSeason_ShouldSucceed()
    {
        var orchardA = Guid.NewGuid();

        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zoneA = Zone.Create(orchardA, "ZA01", "Khu A", polygon);
        var varietyA = Guid.NewGuid();
        var (baselineA, lStageA, sStageA) = CreateTestBaseline(orchardA, varietyA);

        var seasonA = CropSeason.Create(
            zoneA.Id,
            varietyA,
            lStageA.Id,
            baselineA.Id,
            sStageA.Id,
            "Mùa vụ Vườn A",
            _today,
            baselineLifecycle: baselineA,
            zone: zoneA).Value;

        var expenseResult = OperationalExpense.Create(
            orchardA,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí chở vật tư",
            relatedCropSeasonId: seasonA.Id,
            relatedCropSeason: seasonA);

        Assert.That(expenseResult.IsSuccess, Is.True);
        Assert.That(expenseResult.Value.RelatedCropSeasonId, Is.EqualTo(seasonA.Id));
    }

    [Test]
    public void Create_WithRelatedCropSeasonId_WithoutCropSeasonEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí chở vật tư",
            relatedCropSeasonId: Guid.NewGuid(),
            relatedCropSeason: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.RelatedCropSeasonRequired));
    }

    [Test]
    public void Create_WithRelatedZoneId_WithoutZoneEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí chở vật tư",
            relatedZoneId: Guid.NewGuid(),
            relatedZone: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.RelatedZoneRequired));
    }

    [Test]
    public void Create_WithRelatedCropSeasonId_WithMismatchedCropSeasonEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zone = Zone.Create(orchardId, "ZA01", "Khu A", polygon);
        var variety = Guid.NewGuid();
        var (baseline, lStage, sStage) = CreateTestBaseline(orchardId, variety);

        var season = CropSeason.Create(
            zone.Id,
            variety,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ Vườn A",
            _today,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí",
            relatedCropSeasonId: Guid.NewGuid(),
            relatedCropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.CropSeasonMismatch));
    }

    [Test]
    public void Create_WithRelatedZoneId_WithMismatchedZoneEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zone = Zone.Create(orchardId, "ZA01", "Khu A", polygon);

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí",
            relatedZoneId: Guid.NewGuid(),
            relatedZone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.ZoneMismatch));
    }

    [Test]
    public void Create_WithCrossOrchardZone_ShouldReturnCrossOrchardZoneError()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();

        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var zoneB = Zone.Create(orchardB, "ZB01", "Khu B", polygon);

        var expenseResult = OperationalExpense.Create(
            orchardA,
            _today,
            500000m,
            ExpenseCategory.Transport,
            "Chi phí chở phân bón",
            relatedZoneId: zoneB.Id,
            relatedZone: zoneB);

        Assert.That(expenseResult.IsFailure, Is.True);
        Assert.That(expenseResult.Error, Is.EqualTo(OperationalExpenseErrors.CrossOrchardZone));
    }

    [Test]
    public void Create_WithCancelledCareTask_ShouldReturnRelatedCareTaskCancelled()
    {
        var orchardId = Guid.NewGuid();
        var careTask = CreateValidCareTask(orchardId);
        var cancelResult = careTask.Cancel("No longer needed", new DateTimeOffset(2026, 10, 23, 1, 0, 0, TimeSpan.Zero));
        Assert.That(cancelResult.IsSuccess, Is.True);

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: careTask.Id,
            relatedCareTask: careTask);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.RelatedCareTaskCancelled));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
    }

    [Test]
    public void Create_WithScheduledCareTask_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var careTask = CreateValidCareTask(orchardId);
        Assert.That(careTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));

        var result = OperationalExpense.Create(
            orchardId,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: careTask.Id,
            relatedCareTask: careTask);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RelatedCareTaskId, Is.EqualTo(careTask.Id));
        });
    }

    [Test]
    public void Create_WithCrossOrchardCancelledCareTask_ShouldReturnCrossOrchardCareTaskFirst()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var careTaskB = CreateValidCareTask(orchardB);
        var cancelResult = careTaskB.Cancel("No longer needed", new DateTimeOffset(2026, 10, 23, 1, 0, 0, TimeSpan.Zero));
        Assert.That(cancelResult.IsSuccess, Is.True);

        var result = OperationalExpense.Create(
            orchardA,
            _today,
            100000m,
            ExpenseCategory.ExternalService,
            relatedCareTaskId: careTaskB.Id,
            relatedCareTask: careTaskB);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.CrossOrchardCareTask));
    }
}
