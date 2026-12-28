using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.5 §3: owner edits or cancels a lot awaiting inspection (GBR-125) and records a trip reference (GBR-129).
[TestFixture]
public class DeliveryLotChangesTests
{
    private static readonly Guid _orchardId = Guid.NewGuid();
    private static readonly string[] _allFields = ["DeliveredQuantity", "DeliveryDate", "DeliveryInformation", "DeliveryTripReference"];
    private static readonly DateTimeOffset _at = new(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);

    internal static DeliveryLot NewLot(decimal quantity = 10m, string? trip = null, decimal? substandardPrice = null)
    {
        var geom = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
            new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
        var zone = Zone.Create(_orchardId, "Zone 1", geom);
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(_orchardId, varietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(10, "Production").Value;
        var seasonal = stage.AddSeasonalStage(10, "Harvest").Value;
        var season = CropSeason.Create(zone.Id, varietyId, stage.Id, lifecycle.Id, seasonal.Id, "Season 2026",
            new DateOnly(2026, 1, 1), baselineLifecycle: lifecycle, zone: zone).Value;
        var contract = OutputContract.Create("HD-LOT-01", "Buyer", new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)).Value;
        var item = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "GlobalGAP", 1000m, 35000m, new DateOnly(2026, 12, 20), varietyId).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, "SR-01").Value;
        var supply = request.AddItem(item.Id, 1000m, "GlobalGAP", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 20), 30_000m, substandardPrice, 500m).Value;
        var allocation = ContractAllocation.Create(_orchardId, supply.Id, 500m, new DateOnly(2026, 11, 1)).Value;
        return DeliveryLot.Create("LOT-01", _orchardId, supply.Id, season.Id, zone.Id, new DateOnly(2026, 12, 5), quantity, _at,
            season, zone, contract, supply, item, "Collection point", allocation, deliveryTripReference: trip).Value;
    }

    // GBR-124: the orchard is paid for a lot at the prices in force when it recorded the lot, whatever changes afterwards.
    [Test]
    public void Create_KeepsThePricesInForce()
    {
        var lot = NewLot(substandardPrice: 12_000m);
        Assert.Multiple(() =>
        {
            Assert.That(lot.AgreedMemberPurchasePrice, Is.EqualTo(30_000m));
            Assert.That(lot.AgreedDowngradedPrice, Is.EqualTo(12_000m));
            Assert.That(lot.AgreedServiceFeePerUnit, Is.EqualTo(500m));
        });
    }

    [TestCase(12_000, 12_000)]
    [TestCase(null, 9_000)]
    public void AgreeDowngradedPrice_OnlyFillsAMissingPrice(int? atDelivery, int expected)
    {
        var lot = NewLot(substandardPrice: atDelivery);
        lot.AgreeDowngradedPrice(9_000m);
        Assert.That(lot.AgreedDowngradedPrice, Is.EqualTo((decimal)expected));
    }

    [TestCase(null, null)]
    [TestCase("   ", null)]
    [TestCase("  TRIP-01  ", "TRIP-01")]
    public void Create_TripReference_IsTrimmedOrNull(string? input, string? expected)
    {
        Assert.That(NewLot(trip: input).DeliveryTripReference, Is.EqualTo(expected));
    }

    [Test]
    public void Create_TripReferenceTooLong_Fails()
    {
        var ok = NewLot();
        var result = DeliveryLot.Create("LOT-02", ok.MemberOrchardId, ok.SupplyRequestItemId, ok.CropSeasonId, ok.ZoneId,
            ok.DeliveryDate, 1m, _at, null!, null!, null!, null!, null!, "Info", deliveryTripReference: new string('T', 51));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.DeliveryTripReferenceTooLong"));
    }

    [Test]
    public void Update_Delivered_AppliesAndReportsChangedFields()
    {
        var lot = NewLot();
        var result = lot.Update(12.5m, new DateOnly(2026, 12, 6), "  New point  ", "TRIP-9");
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(_allFields));
            Assert.That(lot.DeliveredQuantity, Is.EqualTo(12.5m));
            Assert.That(lot.DeliveryDate, Is.EqualTo(new DateOnly(2026, 12, 6)));
            Assert.That(lot.DeliveryInformation, Is.EqualTo("New point"));
            Assert.That(lot.DeliveryTripReference, Is.EqualTo("TRIP-9"));
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
        });
    }

    [Test]
    public void Update_SameValues_FailsNoChanges()
    {
        var lot = NewLot(trip: "TRIP-1");
        var result = lot.Update(10m, lot.DeliveryDate, " Collection point ", " TRIP-1 ");
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.NoChanges"));
    }

    [TestCase("0", "", "DeliveryLot.DeliveredQuantityMustBePositive")]
    [TestCase("1.00001", "", "DeliveryLot.MassConservationViolation")]
    [TestCase("5", " ", "DeliveryLot.DeliveryInformationRequired")]
    public void Update_InvalidInput_FailsAndChangesNothing(string quantity, string information, string code)
    {
        var lot = NewLot();
        var result = lot.Update(decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), lot.DeliveryDate,
            information.Length == 0 ? "Other" : information, null);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(lot.DeliveredQuantity, Is.EqualTo(10m));
        Assert.That(lot.DeliveryInformation, Is.EqualTo("Collection point"));
    }

    [Test]
    public void Update_Inspected_FailsNotEditable()
    {
        var lot = NewLot();
        lot.Receive(10m, null, _at, Guid.NewGuid());
        lot.Inspect(10m, 0m, "Good", _at, Guid.NewGuid());
        var result = lot.Update(11m, lot.DeliveryDate, "Other", null);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
    }

    [Test]
    public void Cancel_Delivered_RecordsReasonAndBlocksFurtherChanges()
    {
        var lot = NewLot();
        var result = lot.Cancel("  Wrong quantity  ", _at);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Cancelled));
            Assert.That(lot.CancellationReason, Is.EqualTo("Wrong quantity"));
            Assert.That(lot.CancelledAt, Is.EqualTo(_at));
            Assert.That(lot.Cancel("Again", _at).Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
            Assert.That(lot.Update(1m, lot.DeliveryDate, "x", null).Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
            Assert.That(lot.Inspect(10m, 0m, "Good", _at, Guid.NewGuid()).Error.Code, Is.EqualTo("DeliveryLot.InvalidStatusForInspection"));
        });
    }

    [Test]
    public void Cancel_Inspected_FailsNotEditable()
    {
        var lot = NewLot();
        lot.Receive(10m, null, _at, Guid.NewGuid());
        lot.Inspect(10m, 0m, "Good", _at, Guid.NewGuid());
        Assert.That(lot.Cancel("Reason", _at).Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
        Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
    }

    [TestCase(DeliveryLotStatus.Delivered, 10, 10)]
    [TestCase(DeliveryLotStatus.Inspected, 10, 7)]
    [TestCase(DeliveryLotStatus.Cancelled, 10, 0)]
    public void CountedQuantity_FollowsStatus(DeliveryLotStatus status, decimal delivered, decimal expected)
    {
        var lot = NewLot(delivered);
        if (status == DeliveryLotStatus.Inspected)
        {
            lot.Receive(10m, null, _at, Guid.NewGuid());
            lot.Inspect(7m, 3m, "Partly bruised", _at, Guid.NewGuid(), rejectionReason: "Bruised",
                disposition: new RejectionDisposition(0m, 3m, 0m, null));
        }
        else if (status == DeliveryLotStatus.Cancelled)
        {
            lot.Cancel("Mistake", _at);
        }
        Assert.That(DeliveryLot.CountedQuantity(lot.Status, lot.DeliveredQuantity, lot.ReceivedQuantity, lot.AcceptedQuantity), Is.EqualTo(expected));
    }
}
