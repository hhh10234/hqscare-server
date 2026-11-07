using System.Reflection;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class VarietyLifecycleEntityTests
{
    private static readonly DateOnly _today = new(2026, 10, 23);

    [Test]
    public void Create_WithValidParameters_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var result = VarietyLifecycle.Create(orchardId, varietyId, _today, version: 1);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.MemberOrchardId, Is.EqualTo(orchardId));
        Assert.That(result.Value.VarietyId, Is.EqualTo(varietyId));
        Assert.That(result.Value.Version, Is.EqualTo(1));
        Assert.That(result.Value.EffectiveDate, Is.EqualTo(_today));
        Assert.That(result.Value.IsCurrent, Is.True);
        Assert.That(result.Value.Stages, Is.Empty);
    }

    [Test]
    public void Create_WithInvalidVersion_ShouldReturnInvalidVersionError()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var zeroResult = VarietyLifecycle.Create(orchardId, varietyId, _today, version: 0);
        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidVersion));

        var negativeResult = VarietyLifecycle.Create(orchardId, varietyId, _today, version: -1);
        Assert.That(negativeResult.IsFailure, Is.True);
        Assert.That(negativeResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidVersion));
    }

    [Test]
    public void AddLifecycleStage_WithValidStage_ShouldSucceed()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var stageResult = lifecycle.AddLifecycleStage(1, "Kiến thiết cơ bản", "Hướng dẫn chăm sóc năm đầu");

        Assert.That(stageResult.IsSuccess, Is.True);
        Assert.That(stageResult.Value.StageOrder, Is.EqualTo(1));
        Assert.That(stageResult.Value.StageName, Is.EqualTo("Kiến thiết cơ bản"));
        Assert.That(stageResult.Value.TechnicalGuidance, Is.EqualTo("Hướng dẫn chăm sóc năm đầu"));
        Assert.That(lifecycle.Stages, Has.Count.EqualTo(1));
    }

    [Test]
    public void AddLifecycleStage_WithDuplicateStageOrder_ShouldReturnDuplicateStageOrderError()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        lifecycle.AddLifecycleStage(1, "Giai đoạn 1");

        var duplicateResult = lifecycle.AddLifecycleStage(1, "Giai đoạn 1 trùng lặp");

        Assert.That(duplicateResult.IsFailure, Is.True);
        Assert.That(duplicateResult.Error, Is.EqualTo(VarietyLifecycleErrors.DuplicateStageOrder));
    }

    [Test]
    public void AddLifecycleStage_WithInvalidStageOrder_ShouldReturnInvalidStageOrderError()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var zeroResult = lifecycle.AddLifecycleStage(0, "Stage 0");
        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidStageOrder));

        var negativeResult = lifecycle.AddLifecycleStage(-1, "Stage negative");
        Assert.That(negativeResult.IsFailure, Is.True);
        Assert.That(negativeResult.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidStageOrder));
    }

    [Test]
    public void AddLifecycleStage_WithEmptyStageName_ShouldReturnStageNameRequiredError()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var result = lifecycle.AddLifecycleStage(1, "   ");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.StageNameRequired));
    }

    [Test]
    public void SeasonalStage_AddCareAction_Recurring_WithValidInterval_ShouldSucceed()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var seasonalStageResult = lifecycleStage.AddSeasonalStage(1, "Nuôi trái");
        Assert.That(seasonalStageResult.IsSuccess, Is.True);
        var seasonalStage = seasonalStageResult.Value;

        var actionResult = seasonalStage.AddCareAction(
            "Tưới nước",
            CareActionRecurrence.Recurring,
            cycleIntervalDays: 7,
            milestone: null,
            instructions: "Tưới 20L mỗi gốc",
            defaultInventoryItemId: null,
            defaultQuantity: null);

        Assert.That(actionResult.IsSuccess, Is.True);
        Assert.That(actionResult.Value.CareType, Is.EqualTo("Tưới nước"));
        Assert.That(actionResult.Value.Recurrence, Is.EqualTo(CareActionRecurrence.Recurring));
        Assert.That(actionResult.Value.CycleIntervalDays, Is.EqualTo(7));
        Assert.That(actionResult.Value.Milestone, Is.Null);
    }

    [Test]
    public void SeasonalStage_AddCareAction_OneTime_WithValidMilestone_ShouldSucceed()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var actionResult = seasonalStage.AddCareAction(
            "Tỉa cành tạo tán",
            CareActionRecurrence.OneTime,
            cycleIntervalDays: null,
            milestone: "Sau thu hoạch 15 ngày",
            instructions: "Tỉa cành tăm, cành sâu bệnh",
            defaultInventoryItemId: null,
            defaultQuantity: null);

        Assert.That(actionResult.IsSuccess, Is.True);
        Assert.That(actionResult.Value.Recurrence, Is.EqualTo(CareActionRecurrence.OneTime));
        Assert.That(actionResult.Value.Milestone, Is.EqualTo("Sau thu hoạch 15 ngày"));
        Assert.That(actionResult.Value.CycleIntervalDays, Is.Null);
    }

    [Test]
    public void SeasonalStage_AddCareAction_Recurring_WithoutCycleInterval_ShouldReturnInvalidRecurrenceRule()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var result = seasonalStage.AddCareAction(
            "Bón phân",
            CareActionRecurrence.Recurring,
            cycleIntervalDays: null,
            milestone: null,
            instructions: null,
            defaultInventoryItemId: null,
            defaultQuantity: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidRecurrenceRule));
    }

    [Test]
    public void SeasonalStage_AddCareAction_OneTime_WithoutMilestone_ShouldReturnInvalidRecurrenceRule()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var result = seasonalStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            cycleIntervalDays: null,
            milestone: "   ",
            instructions: null,
            defaultInventoryItemId: null,
            defaultQuantity: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidRecurrenceRule));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithNegativeQuantity_ShouldReturnInvalidDefaultQuantity()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var result = seasonalStage.AddCareAction(
            "Bón NPK",
            CareActionRecurrence.Recurring,
            cycleIntervalDays: 14,
            milestone: null,
            instructions: null,
            defaultInventoryItemId: null,
            defaultQuantity: -1.5m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidDefaultQuantity));
    }

    [Test]
    public void CreateNewVersion_ShouldIncrementVersionAndDeactivatePrevious()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var nextVersionDate = _today.AddDays(30);
        var nextVersionResult = lifecycle.CreateNewVersion(nextVersionDate);

        Assert.That(nextVersionResult.IsSuccess, Is.True);
        var nextVersion = nextVersionResult.Value;
        Assert.That(lifecycle.IsCurrent, Is.False);
        Assert.That(nextVersion.Version, Is.EqualTo(2));
        Assert.That(nextVersion.EffectiveDate, Is.EqualTo(nextVersionDate));
        Assert.That(nextVersion.IsCurrent, Is.True);
    }

    [Test]
    public void CreateNewVersion_WithFullHierarchy_ShouldDeepCopyTreeWithNewIdsAndPreserveImmutability()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var item = InventoryItem.CreateReusableTool(orchardId, "Dụng cụ tưới", unitId).Value;

        var v1 = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var stage1 = v1.AddLifecycleStage(1, "Kiến thiết cơ bản", "Guidance 1").Value;
        var sstage1 = stage1.AddSeasonalStage(1, "Giai đoạn 1").Value;
        sstage1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null, "20L", item.Id, 10m, defaultInventoryItem: item);
        sstage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch", "Tỉa kỹ", null, null);

        var v2Date = _today.AddDays(60);
        var v2Result = v1.CreateNewVersion(v2Date);

        Assert.That(v2Result.IsSuccess, Is.True);
        var v2 = v2Result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(v1.IsCurrent, Is.False);
            Assert.That(v2.IsCurrent, Is.True);
            Assert.That(v2.Version, Is.EqualTo(2));
            Assert.That(v2.Id, Is.Not.EqualTo(v1.Id));

            Assert.That(v2.Stages, Has.Count.EqualTo(1));
            var v2Stage = v2.Stages.First();
            Assert.That(v2Stage.Id, Is.Not.EqualTo(stage1.Id));
            Assert.That(v2Stage.VarietyLifecycleId, Is.EqualTo(v2.Id));
            Assert.That(v2Stage.StageName, Is.EqualTo("Kiến thiết cơ bản"));

            Assert.That(v2Stage.SeasonalStages, Has.Count.EqualTo(1));
            var v2SStage = v2Stage.SeasonalStages.First();
            Assert.That(v2SStage.Id, Is.Not.EqualTo(sstage1.Id));
            Assert.That(v2SStage.LifecycleStageId, Is.EqualTo(v2Stage.Id));
            Assert.That(v2SStage.StageName, Is.EqualTo("Giai đoạn 1"));

            Assert.That(v2SStage.CareActions, Has.Count.EqualTo(2));
            var recurring = v2SStage.CareActions.First(a => a.Recurrence == CareActionRecurrence.Recurring);
            Assert.That(recurring.SeasonalStageId, Is.EqualTo(v2SStage.Id));
            Assert.That(recurring.CycleIntervalDays, Is.EqualTo(7));
            Assert.That(recurring.DefaultInventoryItemId, Is.EqualTo(item.Id));
            Assert.That(recurring.DefaultInventoryItem, Is.Not.Null);
            Assert.That(recurring.DefaultQuantity, Is.EqualTo(10m));

            var oneTime = v2SStage.CareActions.First(a => a.Recurrence == CareActionRecurrence.OneTime);
            Assert.That(oneTime.SeasonalStageId, Is.EqualTo(v2SStage.Id));
            Assert.That(oneTime.Milestone, Is.EqualTo("Sau thu hoạch"));
        });

        // Verify independent mutable tree (adding stage to v2 does not mutate v1)
        v2.AddLifecycleStage(2, "Kinh doanh");
        Assert.That(v1.Stages, Has.Count.EqualTo(1));
        Assert.That(v2.Stages, Has.Count.EqualTo(2));
    }

    [Test]
    public void CreateNewVersion_WithEffectiveDateBeforeCurrent_ShouldReturnInvalidEffectiveDate()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var result = lifecycle.CreateNewVersion(_today.AddDays(-1));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("VarietyLifecycle.InvalidEffectiveDate"));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithCrossOrchardInventoryItem_ShouldReturnCrossOrchardError()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardA, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var foreignItem = InventoryItem.CreateReusableTool(orchardB, "Kéo cắt cành", unitId).Value;

        var result = sStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInventoryItemId: foreignItem.Id,
            defaultQuantity: null,
            defaultInventoryItem: foreignItem);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.CrossOrchardInventoryItem));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithSameOrchardInventoryItem_ShouldSucceed()
    {
        var orchardA = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardA, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var sameOrchardItem = InventoryItem.CreateReusableTool(orchardA, "Kéo cắt cành", unitId).Value;

        var result = sStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInventoryItemId: sameOrchardItem.Id,
            defaultQuantity: null,
            defaultInventoryItem: sameOrchardItem);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.DefaultInventoryItemId, Is.EqualTo(sameOrchardItem.Id));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithDefaultInventoryItemId_WithoutEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var result = sStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInventoryItemId: Guid.NewGuid(),
            defaultQuantity: null,
            defaultInventoryItem: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CareAction.InventoryItemRequired"));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithDefaultInventoryItemId_WithMismatchedEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var item = InventoryItem.CreateReusableTool(orchardId, "Kéo cắt cành", unitId).Value;

        var result = sStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInventoryItemId: Guid.NewGuid(),
            defaultQuantity: null,
            defaultInventoryItem: item);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CareAction.InventoryItemMismatch"));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WhenParentLifecycleNotAttached_ShouldReturnLifecycleOrchardUnverifiable()
    {
        var detachedStage = (SeasonalStage)Activator.CreateInstance(
            typeof(SeasonalStage),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            args: [Guid.NewGuid(), Guid.NewGuid(), 1, "Tách rời"],
            culture: null)!;
        var unitId = Guid.NewGuid();
        var item = InventoryItem.CreateReusableTool(Guid.NewGuid(), "Kéo cắt cành", unitId).Value;

        var result = detachedStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInventoryItemId: item.Id,
            defaultQuantity: null,
            defaultInventoryItem: item);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CareAction.LifecycleOrchardUnverifiable"));
    }

    [Test]
    public void CreateNextVersion_WhenCurrent_ShouldIncrementVersionAndDeactivatePrevious()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var nextVersionDate = _today.AddDays(30);
        var nextVersionResult = lifecycle.CreateNextVersion(nextVersionDate);

        Assert.That(nextVersionResult.IsSuccess, Is.True);
        var nextVersion = nextVersionResult.Value;
        Assert.That(lifecycle.IsCurrent, Is.False);
        Assert.That(nextVersion.Version, Is.EqualTo(2));
        Assert.That(nextVersion.EffectiveDate, Is.EqualTo(nextVersionDate));
        Assert.That(nextVersion.IsCurrent, Is.True);
        Assert.That(nextVersion.Stages, Is.Empty);
    }

    [Test]
    public void CreateNextVersion_WhenNotCurrent_ShouldReturnCannotUpdateHistoricalVersion()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;
        var nextResult = lifecycle.CreateNextVersion(_today.AddDays(15));
        Assert.That(nextResult.IsSuccess, Is.True);

        // lifecycle is now historical (IsCurrent = false)
        var historicalUpdateResult = lifecycle.CreateNextVersion(_today.AddDays(30));

        Assert.That(historicalUpdateResult.IsFailure, Is.True);
        Assert.That(historicalUpdateResult.Error, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersion));
    }

    [Test]
    public void CreateNextVersion_WhenEffectiveDateBeforeCurrent_ShouldReturnEffectiveDatePrecedesCurrent()
    {
        var lifecycle = VarietyLifecycle.Create(Guid.NewGuid(), Guid.NewGuid(), _today, 1).Value;

        var result = lifecycle.CreateNextVersion(_today.AddDays(-5));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent));
    }
}
