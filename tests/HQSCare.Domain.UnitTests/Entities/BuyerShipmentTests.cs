using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class BuyerShipmentTests
{
    private static readonly DateOnly _today = new(2026, 12, 20);

    private static BuyerShipment Ship(decimal quantity = 10m) =>
        BuyerShipment.Create(Guid.NewGuid(), " GH-01 ", _today, " Truck 1 ", [new BuyerShipmentLot(Guid.NewGuid(), "LOT-1", quantity, 10m)], _today).Value;

    [Test]
    public void Create_Valid_TrimsAndKeepsLines()
    {
        var shipment = Ship();
        Assert.Multiple(() =>
        {
            Assert.That(shipment.ShipmentCode, Is.EqualTo("GH-01"));
            Assert.That(shipment.Note, Is.EqualTo("Truck 1"));
            Assert.That(shipment.Lines.Single().Quantity, Is.EqualTo(10m));
        });
    }

    [Test]
    public void Create_AboveUnshippedQuantity_NamesTheLot()
    {
        var result = BuyerShipment.Create(Guid.NewGuid(), "GH-02", _today, null, [new BuyerShipmentLot(Guid.NewGuid(), "LOT-7", 10.0001m, 10m)], _today);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(BuyerShipmentErrors.ExceedsUnshippedCode));
            Assert.That(result.Error.Description, Does.Contain("LOT-7"));
        });
    }

    [TestCase("empty")]
    [TestCase("duplicate")]
    [TestCase("zero")]
    [TestCase("scale")]
    public void Create_InvalidLines_Fail(string variant)
    {
        var lot = Guid.NewGuid();
        BuyerShipmentLot[] lots = variant switch
        {
            "empty" => [],
            "duplicate" => [new(lot, "A", 1m, 10m), new(lot, "A", 1m, 10m)],
            "zero" => [new(lot, "A", 0m, 10m)],
            _ => [new(lot, "A", 1.00001m, 10m)]
        };
        Assert.That(BuyerShipment.Create(Guid.NewGuid(), "GH-03", _today, null, lots, _today).Error, Is.EqualTo(BuyerShipmentErrors.LinesInvalid));
    }

    // UC-095: fruit cannot leave for the buyer before it reached the cooperative.
    [TestCase(-1, false)]
    [TestCase(0, true)]
    public void Create_ComparesTheDateWithTheArrivalOfItsLots(int days, bool allowed)
    {
        BuyerShipmentLot[] lots = [new(Guid.NewGuid(), "A", 1m, 1m, _today.AddDays(-5)), new(Guid.NewGuid(), "B", 1m, 1m, _today.AddDays(-2))];
        var result = BuyerShipment.Create(Guid.NewGuid(), "GH-05", _today.AddDays(-2 + days), null, lots, _today);
        Assert.That(result.IsSuccess, Is.EqualTo(allowed));
        if (!allowed)
        {
            Assert.That(result.Error, Is.EqualTo(BuyerShipmentErrors.DateInvalid));
        }
    }

    [Test]
    public void Create_FutureDate_Fails() =>
        Assert.That(BuyerShipment.Create(Guid.NewGuid(), "GH-04", _today.AddDays(1), null, [new BuyerShipmentLot(Guid.NewGuid(), "A", 1m, 1m)], _today).Error,
            Is.EqualTo(BuyerShipmentErrors.DateInvalid));

    [Test]
    public void RecordReturn_SeveralTimes_NeverExceedsTheLine()
    {
        var shipment = Ship();
        var line = shipment.Lines.Single().Id;
        Assert.That(shipment.RecordReturn(_today, BuyerReturnReason.Quality, null, [new BuyerReturnInput(line, 6m)], _today, null).IsSuccess, Is.True);
        Assert.That(shipment.RecordReturn(_today, BuyerReturnReason.Quality, null, [new BuyerReturnInput(line, 4.0001m)], _today, null).Error,
            Is.EqualTo(BuyerShipmentErrors.ReturnExceedsShipped));
        Assert.That(shipment.RecordReturn(_today, BuyerReturnReason.Other, " wet ", [new BuyerReturnInput(line, 4m)], _today, null).IsSuccess, Is.True);
        Assert.That(shipment.ReturnedOf(line), Is.EqualTo(10m));
    }

    // GBR-148: the 30th day after the end is still allowed.
    [TestCase(30, true)]
    [TestCase(31, false)]
    public void RecordReturn_AfterContractEnded_WithinThirtyDays(int daysAfterEnd, bool allowed)
    {
        var shipment = Ship();
        var result = shipment.RecordReturn(_today, BuyerReturnReason.PesticideResidue, null, [new BuyerReturnInput(shipment.Lines.Single().Id, 1m)],
            _today.AddDays(daysAfterEnd), _today);
        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(allowed ? null : BuyerShipmentErrors.ReturnPeriodEndedCode));
    }

    [Test]
    public void RecordReturn_BeforeShipmentOrOfAnotherShipment_Fails()
    {
        var shipment = Ship();
        var line = shipment.Lines.Single().Id;
        Assert.Multiple(() =>
        {
            Assert.That(shipment.RecordReturn(_today.AddDays(-1), BuyerReturnReason.Quality, null, [new BuyerReturnInput(line, 1m)], _today, null).Error,
                Is.EqualTo(BuyerShipmentErrors.DateInvalid));
            Assert.That(shipment.RecordReturn(_today, BuyerReturnReason.Quality, null, [new BuyerReturnInput(Guid.NewGuid(), 1m)], _today, null).Error,
                Is.EqualTo(BuyerShipmentErrors.LinesInvalid));
        });
    }
}
