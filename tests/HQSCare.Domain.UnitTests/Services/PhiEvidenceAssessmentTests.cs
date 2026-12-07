using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

[TestFixture]
public sealed class PhiEvidenceAssessmentTests
{
    private static readonly DateOnly Start = new(2026, 12, 1);

    [TestCase(7, PhiAssessmentStatus.Violation)]
    [TestCase(8, PhiAssessmentStatus.Compliant)]
    public void Assess_UsesActualDateAndIncludesTheBoundary(int harvestDay, PhiAssessmentStatus expected)
    {
        var result = PhiEvidenceAssessment.Evaluate(Start, new DateOnly(2026, 12, harvestDay),
            [new(Start, 7)], [new(Start, Start.AddDays(10), false)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(expected));
            Assert.That(result.EarliestSafeHarvestDate, Is.EqualTo(Start.AddDays(7)));
        });
    }

    [Test]
    public void Assess_KnownViolationSurvivesMissingLabelAndContradictoryNonUse()
    {
        var result = PhiEvidenceAssessment.Evaluate(Start, Start.AddDays(6),
            [new(Start, 7), new(Start.AddDays(1), null)], [new(Start, Start.AddDays(6), true)]);

        PhiReasonCode[] expected =
        [
            PhiReasonCode.HarvestBeforeSafeDate,
            PhiReasonCode.MissingLabelBasis,
            PhiReasonCode.ConflictingNonUseEvidence
        ];
        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(PhiAssessmentStatus.Violation));
            Assert.That(result.EarliestSafeHarvestDate, Is.Null);
            Assert.That(result.ReasonCodes, Is.EquivalentTo(expected));
        });
    }

    [Test]
    public void Assess_RequiresContinuousDatedCoverageAndDistinguishesVerifiedZero()
    {
        var absent = PhiEvidenceAssessment.Evaluate(Start, Start, [new(Start, 0)], []);
        var gap = PhiEvidenceAssessment.Evaluate(Start, Start.AddDays(2), [],
            [new(Start, Start, true), new(Start.AddDays(2), Start.AddDays(2), true)]);
        var zero = PhiEvidenceAssessment.Evaluate(Start, Start, [new(Start, 0)], [new(Start, Start, false)]);

        Assert.Multiple(() =>
        {
            Assert.That(absent.Status, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
            Assert.That(gap.Status, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
            Assert.That(zero.Status, Is.EqualTo(PhiAssessmentStatus.Compliant));
            Assert.That(zero.EarliestSafeHarvestDate, Is.EqualTo(Start));
        });
    }

    [Test]
    public void Assess_UsesLatestSafeDateAcrossApplicableApplications()
    {
        var harvest = Start.AddDays(7);
        var result = PhiEvidenceAssessment.Evaluate(Start, harvest,
            [new(Start, 10), new(Start.AddDays(4), 2), new(harvest.AddDays(1), null)],
            [new(Start, harvest, false)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(PhiAssessmentStatus.Violation));
            Assert.That(result.EarliestSafeHarvestDate, Is.EqualTo(Start.AddDays(10)));
        });
    }
}
