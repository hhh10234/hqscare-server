using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CareTaskLaborCostTests
{
    private static readonly DateOnly _today = new(2026, 10, 25);
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 8, 0, 0, TimeSpan.FromHours(7));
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

    private static (Guid orchardId, Zone zone, CropSeason season, CropSeasonStage stage) CreateValidRoutineContext(Guid? specifiedOrchardId = null)
    {
        var orchardId = specifiedOrchardId ?? Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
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
        return (orchardId, zone, season, stage);
    }

    private static CareTask CreateValidRoutineCareTask(
        Guid orchardId,
        Zone zone,
        CropSeason season,
        CropSeasonStage stage,
        DateOnly? executionDate = null,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        string? notes = null)
    {
        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: executionDate ?? _today.AddDays(1),
            executionMethod: executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: notes);
        Assert.That(taskResult.IsSuccess, Is.True);
        return taskResult.Value;
    }

    private static CareTask CreateTask(CareTaskStatus status, decimal? verifiedLaborCost = null)
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, notes: "Routine care task");

        switch (status)
        {
            case CareTaskStatus.Scheduled:
                break;

            case CareTaskStatus.InProgress:
                {
                    var startResult = task.Start(_now);
                    Assert.That(startResult.IsSuccess, Is.True);
                    break;
                }

            case CareTaskStatus.Completed:
                {
                    var startResult = task.Start(_now);
                    Assert.That(startResult.IsSuccess, Is.True);
                    var compResult = task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");
                    Assert.That(compResult.IsSuccess, Is.True);
                    break;
                }

            case CareTaskStatus.Verified:
                {
                    var startResult = task.Start(_now);
                    Assert.That(startResult.IsSuccess, Is.True);
                    var compResult = task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");
                    Assert.That(compResult.IsSuccess, Is.True);
                    var ownerId = Guid.NewGuid();
                    var verifyResult = task.Verify(ownerId, ownerId, _now.AddHours(3), totalLaborCost: verifiedLaborCost);
                    Assert.That(verifyResult.IsSuccess, Is.True);
                    break;
                }

            case CareTaskStatus.Cancelled:
                {
                    var cancelResult = task.Cancel("No longer needed", _now);
                    Assert.That(cancelResult.IsSuccess, Is.True);
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported task status for test setup.");
        }

        return task;
    }

    [Test]
    public void RecordLaborCost_CompletedTask_SetsCostAndNote()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(350000m, "Two workers", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(350000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Two workers"));
        });
    }

    [Test]
    public void RecordLaborCost_VerifiedTaskWithoutCost_SetsCost()
    {
        var task = CreateTask(CareTaskStatus.Verified, verifiedLaborCost: null);

        var result = task.RecordLaborCost(450000m, "Post-verification record", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(450000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Post-verification record"));
        });
    }

    [Test]
    public void RecordLaborCost_ZeroAmount_IsAccepted()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(0m, "Volunteer work", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.Not.Null);
            Assert.That(task.TotalLaborCost, Is.EqualTo(0m));
        });
    }

    [Test]
    public void RecordLaborCost_MaximumAmount_IsAccepted()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(CareTask.MaxTotalLaborCost, "Max budget", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.TotalLaborCost, Is.EqualTo(CareTask.MaxTotalLaborCost));
    }

    [Test]
    public void RecordLaborCost_BlankNote_StoresNull()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(200000m, "   ", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.LaborCostNote, Is.Null);
    }

    [Test]
    public void RecordLaborCost_NoteIsTrimmed()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(200000m, "  Paid in cash  ", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.LaborCostNote, Is.EqualTo("Paid in cash"));
    }

    [Test]
    public void RecordLaborCost_NoteAtMaxLength_IsAccepted()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var longNote = new string('a', CareTask.MaxLaborCostNoteLength);

        var result = task.RecordLaborCost(200000m, longNote, null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.LaborCostNote, Is.EqualTo(longNote));
    }

    [Test]
    public void RecordLaborCost_ScheduledTask_ReturnsNotAllowed()
    {
        var task = CreateTask(CareTaskStatus.Scheduled);

        var result = task.RecordLaborCost(200000m, "Note", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostNotAllowed));
            Assert.That(task.TotalLaborCost, Is.Null);
        });
    }

    [Test]
    public void RecordLaborCost_InProgressTask_ReturnsNotAllowed()
    {
        var task = CreateTask(CareTaskStatus.InProgress);

        var result = task.RecordLaborCost(200000m, "Note", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostNotAllowed));
            Assert.That(task.TotalLaborCost, Is.Null);
        });
    }

    [Test]
    public void RecordLaborCost_CancelledTask_ReturnsNotAllowed()
    {
        var task = CreateTask(CareTaskStatus.Cancelled);

        var result = task.RecordLaborCost(200000m, "Note", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostNotAllowed));
            Assert.That(task.TotalLaborCost, Is.Null);
        });
    }

    [Test]
    public void RecordLaborCost_NegativeAmount_ReturnsInvalid()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(-0.01m, "Negative", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
    }

    [Test]
    public void RecordLaborCost_ThreeDecimalPlaces_ReturnsInvalid()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(100.005m, "Too precise", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
            Assert.That(task.TotalLaborCost, Is.Null);
        });
    }

    [Test]
    public void RecordLaborCost_AboveMaximum_ReturnsInvalid()
    {
        var task = CreateTask(CareTaskStatus.Completed);

        var result = task.RecordLaborCost(CareTask.MaxTotalLaborCost + 0.01m, "Overflow", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
    }

    [Test]
    public void RecordLaborCost_NoteTooLong_ReturnsInvalid()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var tooLongNote = new string('a', CareTask.MaxLaborCostNoteLength + 1);

        var result = task.RecordLaborCost(200000m, tooLongNote, null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
    }

    [Test]
    public void RecordLaborCost_ReasonTooLong_ReturnsInvalid()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(200000m, "Initial", null);
        Assert.That(initial.IsSuccess, Is.True);

        var tooLongReason = new string('a', CareTask.MaxLaborCostCorrectionReasonLength + 1);
        var result = task.RecordLaborCost(250000m, "Correction", tooLongReason);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
    }

    [Test]
    public void RecordLaborCost_InvalidAmountOnScheduledTask_ReturnsInvalidBeforeStatus()
    {
        var task = CreateTask(CareTaskStatus.Scheduled);

        var result = task.RecordLaborCost(-1m, "Negative amount", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidLaborCost));
    }

    [Test]
    public void RecordLaborCost_FirstRecord_DoesNotNeedReason()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        Assert.That(task.TotalLaborCost, Is.Null);

        var result = task.RecordLaborCost(300000m, "First record", null);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.TotalLaborCost, Is.EqualTo(300000m));
    }

    [Test]
    public void RecordLaborCost_Correction_WithoutReason_ReturnsReasonRequired()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Initial", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(650000m, "Updated", null);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostCorrectionReasonRequired));
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
        });
    }

    [Test]
    public void RecordLaborCost_Correction_BlankReason_ReturnsReasonRequired()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Initial", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(650000m, "Updated", "   ");

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostCorrectionReasonRequired));
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
        });
    }

    [Test]
    public void RecordLaborCost_Correction_WithReason_ReplacesAmount()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Initial", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(650000m, "Updated", "Overtime added");

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.TotalLaborCost, Is.EqualTo(650000m));
    }

    [Test]
    public void RecordLaborCost_Correction_SameAmountAndNote_ReturnsUnchanged()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Crew A", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(500000.00m, " Crew A ", "Check");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.LaborCostUnchanged));
    }

    [Test]
    public void RecordLaborCost_Correction_NoteOnly_Succeeds()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Crew A", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(500000m, "Crew B", "Wrong crew");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Crew B"));
        });
    }

    [Test]
    public void RecordLaborCost_Correction_ClearingNote_Succeeds()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Crew A", null);
        Assert.That(initial.IsSuccess, Is.True);

        var result = task.RecordLaborCost(500000m, null, "Remove note");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.LaborCostNote, Is.Null);
        });
    }

    [Test]
    public void RecordLaborCost_CostSetAtVerification_IsTreatedAsCorrection()
    {
        var task = CreateTask(CareTaskStatus.Verified, verifiedLaborCost: 50000m);

        var failResult = task.RecordLaborCost(70000m, null, null);
        Assert.That(failResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(failResult.Error, Is.EqualTo(CareTaskErrors.LaborCostCorrectionReasonRequired));
            Assert.That(task.TotalLaborCost, Is.EqualTo(50000m));
        });

        var successResult = task.RecordLaborCost(70000m, null, "Tip included");
        Assert.That(successResult.IsSuccess, Is.True);
        Assert.That(task.TotalLaborCost, Is.EqualTo(70000m));
    }

    [Test]
    public void RecordLaborCost_Failure_LeavesCostAndNoteUntouched()
    {
        var task = CreateTask(CareTaskStatus.Completed);
        var initial = task.RecordLaborCost(500000m, "Crew A", null);
        Assert.That(initial.IsSuccess, Is.True);

        var failResult = task.RecordLaborCost(650000m, "Crew B", null);

        Assert.That(failResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(failResult.Error, Is.EqualTo(CareTaskErrors.LaborCostCorrectionReasonRequired));
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Crew A"));
        });
    }

    [Test]
    public void RecordLaborCost_Success_DoesNotChangeStatusOrVerification()
    {
        var task = CreateTask(CareTaskStatus.Verified, verifiedLaborCost: 50000m);
        var expectedStatus = task.Status;
        var expectedVerifiedAt = task.VerifiedAt;
        var expectedVerifiedByUserId = task.VerifiedByUserId;

        var result = task.RecordLaborCost(80000m, "Adjustment", "Correction needed");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(expectedStatus));
            Assert.That(task.VerifiedAt, Is.EqualTo(expectedVerifiedAt));
            Assert.That(task.VerifiedByUserId, Is.EqualTo(expectedVerifiedByUserId));
            Assert.That(task.TotalLaborCost, Is.EqualTo(80000m));
        });
    }
}
