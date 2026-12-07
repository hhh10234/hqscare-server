using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

[TestFixture]
public class PhiComplianceGuardTests
{
    private static readonly DateOnly _harvestDate = new(2026, 12, 20);

    [Test]
    public void Evaluate_WhenHarvestIsOnOrAfterSafeDate_ReturnsNoWarning()
    {
        var appDate = _harvestDate.AddDays(-14);
        var applications = new[]
        {
            new VerifiedChemicalApplicationSnapshot(
                Guid.NewGuid(),
                appDate,
                Guid.NewGuid(),
                "Copper Fungicide",
                "REG-14D",
                PreHarvestIntervalDays: 14),
            new VerifiedChemicalApplicationSnapshot(
                Guid.NewGuid(),
                _harvestDate.AddDays(-1),
                Guid.NewGuid(),
                "Organic Humic",
                null,
                PreHarvestIntervalDays: 0)
        };

        var assessment = PhiComplianceGuard.Evaluate(_harvestDate, applications);

        Assert.Multiple(() =>
        {
            Assert.That(assessment.HasWarning, Is.False);
            Assert.That(assessment.WarningDetails, Is.Null);
        });
    }

    [Test]
    public void Evaluate_WhenHarvestPrecedesSafeDate_ReturnsDetailedPhiWarning()
    {
        var appDate = _harvestDate.AddDays(-10);
        var applications = new[]
        {
            new VerifiedChemicalApplicationSnapshot(
                Guid.NewGuid(),
                appDate,
                Guid.NewGuid(),
                "Abamectin 1.8EC",
                "VN-0042",
                PreHarvestIntervalDays: 14)
        };

        var assessment = PhiComplianceGuard.Evaluate(_harvestDate, applications);

        Assert.Multiple(() =>
        {
            Assert.That(assessment.HasWarning, Is.True);
            Assert.That(assessment.WarningDetails, Is.Not.Null);
            Assert.That(assessment.WarningDetails, Does.Contain("PHI warning"));
            Assert.That(assessment.WarningDetails, Does.Contain("Abamectin 1.8EC [VN-0042]"));
            Assert.That(assessment.WarningDetails, Does.Contain("PHI 14d"));
            Assert.That(assessment.WarningDetails, Does.Contain("safe from 2026-12-24"));
            Assert.That(assessment.WarningDetails, Does.Contain("4d short"));
        });
    }

    [Test]
    public void Evaluate_WhenMultipleLongViolationsExceedMaxLength_TruncatesTo500Characters()
    {
        var longName = new string('P', 120);
        var applications = Enumerable.Range(1, 6).Select(i =>
            new VerifiedChemicalApplicationSnapshot(
                Guid.NewGuid(),
                _harvestDate.AddDays(-1),
                Guid.NewGuid(),
                $"{longName}-{i}",
                $"REG-{i}",
                PreHarvestIntervalDays: 21)).ToList();

        var assessment = PhiComplianceGuard.Evaluate(_harvestDate, applications);

        Assert.Multiple(() =>
        {
            Assert.That(assessment.HasWarning, Is.True);
            Assert.That(assessment.WarningDetails, Is.Not.Null);
            Assert.That(assessment.WarningDetails!.Length, Is.EqualTo(PhiComplianceGuard.MaxWarningDetailsLength));
            Assert.That(assessment.WarningDetails, Does.EndWith("..."));
        });
    }
}
