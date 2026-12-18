using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class PlantStatusHistoryTests
{
    private static readonly DateOnly _plantingDate = new(2026, 1, 10);
    private static readonly DateOnly _endDate = new(2026, 3, 5);

    [Test]
    public void Build_WhenActive_ReturnsSingleActiveItemAtPlantingDate()
    {
        var items = PlantStatusHistory.Build(PlantLifecycleStatus.Active, _plantingDate, _plantingDate, null);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(_plantingDate));
            Assert.That(items[0].Reason, Is.Null);
        });
    }

    [Test]
    public void Build_WhenActiveWithLaterEffectiveDate_UsesPlantingDate()
    {
        var items = PlantStatusHistory.Build(PlantLifecycleStatus.Active, _plantingDate, new DateOnly(2026, 2, 1), null);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(_plantingDate));
            Assert.That(items[0].Reason, Is.Null);
        });
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void Build_WhenEnded_ReturnsTerminalItemFirstThenActive(PlantLifecycleStatus terminalStatus)
    {
        var items = PlantStatusHistory.Build(terminalStatus, _plantingDate, _endDate, "Waterlogged roots.");

        Assert.That(items, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(terminalStatus));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(_endDate));
            Assert.That(items[0].Reason, Is.EqualTo("Waterlogged roots."));

            Assert.That(items[1].Status, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(items[1].EffectiveDate, Is.EqualTo(_plantingDate));
            Assert.That(items[1].Reason, Is.Null);
        });
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void Build_WhenHistoricalTerminalStartsAndEndsOnSameDay_ReturnsTerminalBeforeInferredActive(
        PlantLifecycleStatus terminalStatus)
    {
        var items = PlantStatusHistory.Build(terminalStatus, _plantingDate, _plantingDate, "Historical registration.");

        Assert.That(items, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(terminalStatus));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(_plantingDate));
            Assert.That(items[0].Reason, Is.EqualTo("Historical registration."));
            Assert.That(items[1].Status, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(items[1].EffectiveDate, Is.EqualTo(_plantingDate));
            Assert.That(items[1].Reason, Is.Null);
        });
    }

    [Test]
    public void Build_WhenEndedWithoutReason_KeepsNullReason()
    {
        var items = PlantStatusHistory.Build(PlantLifecycleStatus.Dead, _plantingDate, _endDate, null);

        Assert.That(items, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(_endDate));
            Assert.That(items[0].Reason, Is.Null);
        });
    }
}
