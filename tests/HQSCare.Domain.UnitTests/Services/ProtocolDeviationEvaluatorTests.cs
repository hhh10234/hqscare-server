using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

[TestFixture]
public class ProtocolDeviationEvaluatorTests
{
    private static readonly DateOnly _today = new(2026, 12, 5);
    private static readonly DateTimeOffset _nowUtc = new(2026, 12, 5, 5, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static (CareAction Action, ExpectedCare Expected) BuildActionAndExpectedCare(
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        CareEnforcementLevel enforcementLevel,
        int allowedToleranceDays)
    {
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.CreatePublished(
            varietyId,
            "VG-TEST-01",
            "VietGAP Standard Protocol",
            _today,
            _today,
            Guid.NewGuid(),
            "Coop Agronomist",
            "Senior Agronomist",
            "CRED-001",
            _nowUtc).Value;

        var lStage = lifecycle.AddLifecycleStage(1, "Bearing").Value;
        var sStage = lStage.AddSeasonalStage(1, "Flowering").Value;
        var action = sStage.AddCareAction(
            careType: "Targeted Spraying",
            recurrence: recurrence,
            cycleIntervalDays: cycleIntervalDays,
            milestone: milestone,
            instructions: "Follow TCVN 11892-1:2017",
            enforcementLevel: enforcementLevel,
            vietGapCriterionCode: "TCVN-3.2.2",
            allowedToleranceDays: allowedToleranceDays,
            recommendedDosage: "20ml/16L",
            preHarvestCutoffDays: 14).Value;

        var orchardId = Guid.NewGuid();
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.0, 10.0),
            new Coordinate(106.01, 10.0),
            new Coordinate(106.01, 10.01),
            new Coordinate(106.0, 10.01),
            new Coordinate(106.0, 10.0)
        ]);
        var zone = Zone.Create(orchardId, "Zone A", polygon);
        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            "Season 2026",
            _today,
            _today.AddDays(90),
            lifecycle,
            zone).Value;

        var oneTimeDates = recurrence == CareActionRecurrence.OneTime
            ? new Dictionary<Guid, DateOnly> { [action.Id] = _today.AddDays(10) }
            : null;
        season.ApplyCarePlan(lifecycle, _today, oneTimeDates, new Dictionary<Guid, DateOnly> { [sStage.Id] = _today.AddDays(30) });

        var expectedCare = season.Stages.Single().ExpectedCares.Single(ec => ec.CareActionId == action.Id);
        return (action, expectedCare);
    }

    [Test]
    public void Evaluate_MandatoryRecurringWithinTolerance_ReturnsWithinToleranceAndAutoApproved()
    {
        var (action, expected) = BuildActionAndExpectedCare(
            CareActionRecurrence.Recurring, 10, null, CareEnforcementLevel.Mandatory, allowedToleranceDays: 3);

        var result = ProtocolDeviationEvaluator.Evaluate(action, expected, newCycleIntervalDays: 13, newOneTimeDate: null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Classification, Is.EqualTo(CarePlanDeviationClassification.WithinTolerance));
            Assert.That(result.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.AutoApproved));
        });

        using var doc = JsonDocument.Parse(result.BaselineRuleSnapshotJson);
        Assert.Multiple(() =>
        {
            Assert.That(doc.RootElement.GetProperty("enforcementLevel").GetString(), Is.EqualTo("Mandatory"));
            Assert.That(doc.RootElement.GetProperty("allowedToleranceDays").GetInt32(), Is.EqualTo(3));
            Assert.That(doc.RootElement.GetProperty("vietGapCriterionCode").GetString(), Is.EqualTo("TCVN-3.2.2"));
            Assert.That(doc.RootElement.GetProperty("preHarvestCutoffDays").GetInt32(), Is.EqualTo(14));
        });
    }

    [Test]
    public void Evaluate_MandatoryRecurringBeyondTolerance_ReturnsMajorExceptionPendingReview()
    {
        var (action, expected) = BuildActionAndExpectedCare(
            CareActionRecurrence.Recurring, 10, null, CareEnforcementLevel.Mandatory, allowedToleranceDays: 2);

        var result = ProtocolDeviationEvaluator.Evaluate(action, expected, newCycleIntervalDays: 15, newOneTimeDate: null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Classification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(result.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
        });
    }

    [Test]
    public void Evaluate_MandatoryOneTimeBeyondTolerance_ReturnsMajorExceptionPendingReview()
    {
        var (action, expected) = BuildActionAndExpectedCare(
            CareActionRecurrence.OneTime, null, "Fruit set +10d", CareEnforcementLevel.Mandatory, allowedToleranceDays: 2);

        var shiftedDate = expected.ExpectedDate.AddDays(-5);
        var result = ProtocolDeviationEvaluator.Evaluate(action, expected, newCycleIntervalDays: null, newOneTimeDate: shiftedDate);

        Assert.Multiple(() =>
        {
            Assert.That(result.Classification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(result.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
        });
    }

    [Test]
    public void Evaluate_RecommendedBeyondTolerance_ReturnsMinorDeviationAndAutoApproved()
    {
        var (action, expected) = BuildActionAndExpectedCare(
            CareActionRecurrence.Recurring, 7, null, CareEnforcementLevel.Recommended, allowedToleranceDays: 2);

        var result = ProtocolDeviationEvaluator.Evaluate(action, expected, newCycleIntervalDays: 14, newOneTimeDate: null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Classification, Is.EqualTo(CarePlanDeviationClassification.MinorDeviation));
            Assert.That(result.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.AutoApproved));
        });
    }

    [Test]
    public void Evaluate_AdvisoryLargeDeviation_AlwaysReturnsWithinToleranceAndAutoApproved()
    {
        var (action, expected) = BuildActionAndExpectedCare(
            CareActionRecurrence.OneTime, null, "Optional foliar feed", CareEnforcementLevel.Advisory, allowedToleranceDays: 0);

        var result = ProtocolDeviationEvaluator.Evaluate(
            action, expected, newCycleIntervalDays: null, newOneTimeDate: expected.ExpectedDate.AddDays(30));

        Assert.Multiple(() =>
        {
            Assert.That(result.Classification, Is.EqualTo(CarePlanDeviationClassification.WithinTolerance));
            Assert.That(result.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.AutoApproved));
        });
    }
}
