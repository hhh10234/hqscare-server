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
            defaultInputProductId: null,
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
            defaultInputProductId: null,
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
            defaultInputProductId: null,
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
            defaultInputProductId: null,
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
            defaultInputProductId: null,
            defaultQuantity: -1.5m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.InvalidDefaultQuantity));
    }

    [Test]
    public void CreateNextPublishedVersion_ShouldIncrementVersionAndSupersedePrevious()
    {
        var approverId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-DUR-001",
            "VietGAP Durian Protocol",
            _today,
            _today,
            approverId,
            "Dr. Nguyen",
            "Chief Agronomist",
            "VG-CERT-001",
            DateTimeOffset.UtcNow).Value;

        var nextVersionDate = _today.AddDays(30);
        var nextVersionResult = lifecycle.CreateNextPublishedVersion(
            "VietGAP Durian Protocol v2",
            nextVersionDate,
            nextVersionDate,
            approverId,
            "Dr. Nguyen",
            "Chief Agronomist",
            "VG-CERT-001",
            DateTimeOffset.UtcNow,
            "Updated irrigation and pest cutoff windows.");

        Assert.That(nextVersionResult.IsSuccess, Is.True);
        var nextVersion = nextVersionResult.Value;
        Assert.That(lifecycle.IsCurrent, Is.False);
        Assert.That(lifecycle.Status, Is.EqualTo(ProtocolLifecycleStatus.Superseded));
        Assert.That(nextVersion.Version, Is.EqualTo(2));
        Assert.That(nextVersion.EffectiveDate, Is.EqualTo(nextVersionDate));
        Assert.That(nextVersion.IsCurrent, Is.True);
        Assert.That(nextVersion.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
    }

    [Test]
    public void CreatePublished_AndAddHierarchy_ShouldPopulateAllMetadata()
    {
        var varietyId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var item = InputProduct.Create(
            "Abamectin 1.8EC",
            "Pesticide",
            "Chai 500ml",
            registrationCode: "MARD-001",
            vietGapPermittedStatus: VietGapPermittedStatus.Restricted,
            preHarvestIntervalDays: 14,
            reEntryIntervalHours: 24);

        var v1 = VarietyLifecycle.CreatePublished(
            varietyId,
            "VG-DUR-002",
            "VietGAP Protocol",
            _today,
            _today,
            approverId,
            "Dr. Tran",
            "Senior Agronomist",
            "VG-CERT-002",
            DateTimeOffset.UtcNow).Value;
        var stage1 = v1.AddLifecycleStage(1, "Kiến thiết cơ bản", "Guidance 1", vietGapClauseRef: "TCVN §3.1").Value;
        var sstage1 = stage1.AddSeasonalStage(1, "Giai đoạn 1", expectedDurationDays: 30, vietGapClauseRef: "TCVN §3.2").Value;
        var rec = sstage1.AddCareAction(
            "Phun thuốc BVTV",
            CareActionRecurrence.Recurring,
            7,
            null,
            "Theo đúng liều lượng",
            item.Id,
            10m,
            defaultInputProduct: item,
            enforcementLevel: CareEnforcementLevel.Mandatory,
            vietGapCriterionCode: "VG-3.2.2",
            allowedToleranceDays: 2,
            recommendedDosage: "20ml / 16L",
            preHarvestCutoffDays: 14).Value;
        var oneTime = sstage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch", "Tỉa kỹ", null, null).Value;

        Assert.Multiple(() =>
        {
            Assert.That(v1.IsCurrent, Is.True);
            Assert.That(v1.Version, Is.EqualTo(1));
            Assert.That(v1.Stages, Has.Count.EqualTo(1));
            Assert.That(rec.DefaultInputProductId, Is.EqualTo(item.Id));
            Assert.That(rec.DefaultInputProduct, Is.Not.Null);
            Assert.That(rec.DefaultQuantity, Is.EqualTo(10m));
            Assert.That(rec.EnforcementLevel, Is.EqualTo(CareEnforcementLevel.Mandatory));
            Assert.That(rec.VietGapCriterionCode, Is.EqualTo("VG-3.2.2"));
            Assert.That(oneTime.SeasonalStageId, Is.EqualTo(sstage1.Id));
            Assert.That(oneTime.Milestone, Is.EqualTo("Sau thu hoạch"));
        });
    }

    [Test]
    public void CreateNextPublishedVersion_WithEffectiveDateBeforeCurrent_ShouldReturnEffectiveDatePrecedesCurrent()
    {
        var approverId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-DUR-003",
            "VietGAP Protocol",
            _today,
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-003",
            DateTimeOffset.UtcNow).Value;

        var result = lifecycle.CreateNextPublishedVersion(
            "VietGAP Protocol v2",
            _today.AddDays(-1),
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-003",
            DateTimeOffset.UtcNow,
            "Attempt backdate");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithProhibitedInputProduct_ShouldReturnProhibitedError()
    {
        var orchardA = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardA, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var prohibitedProduct = InputProduct.Create(
            "Banned BHC",
            "Pesticide",
            "Chai 1L",
            vietGapPermittedStatus: VietGapPermittedStatus.Prohibited);

        var result = sStage.AddCareAction(
            "Phun thuốc cấm",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInputProductId: prohibitedProduct.Id,
            defaultQuantity: null,
            defaultInputProduct: prohibitedProduct);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.ProhibitedInputProduct));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithPermittedInputProduct_ShouldSucceed()
    {
        var orchardA = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardA, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var permittedProduct = InputProduct.Create("NPK 20-20-15", "Fertilizer", "Bao 25kg");

        var result = sStage.AddCareAction(
            "Bón phân",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInputProductId: permittedProduct.Id,
            defaultQuantity: null,
            defaultInputProduct: permittedProduct);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.DefaultInputProductId, Is.EqualTo(permittedProduct.Id));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithDefaultInputProductId_WithoutEntity_ShouldFailClosed()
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
            defaultInputProductId: Guid.NewGuid(),
            defaultQuantity: null,
            defaultInputProduct: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CareAction.InputProductRequired"));
    }

    [Test]
    public void SeasonalStage_AddCareAction_WithDefaultInputProductId_WithMismatchedEntity_ShouldFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(1, "Nuôi trái").Value;

        var item = InputProduct.Create("NPK 16-16-8", "Fertilizer", "Bao 25kg");

        var result = sStage.AddCareAction(
            "Tỉa cành",
            CareActionRecurrence.OneTime,
            null,
            "Sau thu hoạch",
            null,
            defaultInputProductId: Guid.NewGuid(),
            defaultQuantity: null,
            defaultInputProduct: item);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CareAction.InputProductMismatch"));
    }

    [Test]
    public void CreateNextPublishedVersion_WhenCurrent_ShouldIncrementVersionAndDeactivatePrevious()
    {
        var approverId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-DUR-004",
            "VietGAP Protocol",
            _today,
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-004",
            DateTimeOffset.UtcNow).Value;

        var nextVersionDate = _today.AddDays(30);
        var nextVersionResult = lifecycle.CreateNextPublishedVersion(
            "VietGAP Protocol v2",
            nextVersionDate,
            nextVersionDate,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-004",
            DateTimeOffset.UtcNow,
            "Routine annual update");

        Assert.That(nextVersionResult.IsSuccess, Is.True);
        var nextVersion = nextVersionResult.Value;
        Assert.That(lifecycle.IsCurrent, Is.False);
        Assert.That(nextVersion.Version, Is.EqualTo(2));
        Assert.That(nextVersion.EffectiveDate, Is.EqualTo(nextVersionDate));
        Assert.That(nextVersion.IsCurrent, Is.True);
        Assert.That(nextVersion.Stages, Is.Empty);
    }

    [Test]
    public void CreateNextPublishedVersion_WhenNotCurrent_ShouldReturnCannotUpdateHistoricalVersion()
    {
        var approverId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-DUR-005",
            "VietGAP Protocol",
            _today,
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-005",
            DateTimeOffset.UtcNow).Value;
        var nextResult = lifecycle.CreateNextPublishedVersion(
            "VietGAP Protocol v2",
            _today.AddDays(15),
            _today.AddDays(15),
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-005",
            DateTimeOffset.UtcNow,
            "Annual update");
        Assert.That(nextResult.IsSuccess, Is.True);

        var historicalUpdateResult = lifecycle.CreateNextPublishedVersion(
            "VietGAP Protocol v3",
            _today.AddDays(30),
            _today.AddDays(30),
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-005",
            DateTimeOffset.UtcNow,
            "Should fail");

        Assert.That(historicalUpdateResult.IsFailure, Is.True);
        Assert.That(historicalUpdateResult.Error, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersion));
    }

    [Test]
    public void CreateNextPublishedVersion_WhenEffectiveDateBeforeCurrent_ShouldReturnEffectiveDatePrecedesCurrent()
    {
        var approverId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-DUR-006",
            "VietGAP Protocol",
            _today,
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-006",
            DateTimeOffset.UtcNow).Value;

        var result = lifecycle.CreateNextPublishedVersion(
            "VietGAP Protocol v2",
            _today.AddDays(-5),
            _today,
            approverId,
            "Dr. Tran",
            "Agronomist",
            "VG-CERT-006",
            DateTimeOffset.UtcNow,
            "Invalid date");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent));
    }
}
