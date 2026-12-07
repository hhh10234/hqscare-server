using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

[TestFixture]
public sealed class PhiScheduleRulesTests
{
    [Test]
    public void MovesInsideTheVerifiedCutoffAreRejected()
    {
        var harvest = new DateOnly(2026, 12, 12);
        var original = harvest.AddDays(-8);
        var decision = PhiScheduleRules.Assess(true, original, harvest.AddDays(-6), harvest, 7);

        Assert.That(decision, Is.EqualTo(CropSeasonErrors.PhiShorteningForbidden));
        Assert.That(PhiScheduleRules.Assess(true, original, harvest.AddDays(-7), harvest, 7), Is.EqualTo(HQSCare.Domain.Common.Error.None));
    }

    [Test]
    public void MovingChemicalLaterRequiresVerifiedHarvestAndLabelEvidence()
    {
        var original = new DateOnly(2026, 12, 1);
        Assert.That(PhiScheduleRules.Assess(true, original, original.AddDays(1), null, 7),
            Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient));
        Assert.That(PhiScheduleRules.Assess(true, original, original.AddDays(1), original.AddDays(10), null),
            Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient));
    }

    [Test]
    public void NonchemicalAndProvablyEarlierMovesCanProceedWithoutPlannedHarvest()
    {
        var original = new DateOnly(2026, 12, 1);
        Assert.That(PhiScheduleRules.Assess(false, original, original.AddDays(1), null, null), Is.EqualTo(HQSCare.Domain.Common.Error.None));
        Assert.That(PhiScheduleRules.Assess(true, original, original.AddDays(-1), null, null), Is.EqualTo(HQSCare.Domain.Common.Error.None));
    }
}
