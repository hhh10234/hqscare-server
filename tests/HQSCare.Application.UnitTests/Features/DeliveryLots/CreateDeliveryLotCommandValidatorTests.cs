using HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.DeliveryLots;

[TestFixture]
public class CreateDeliveryLotCommandValidatorTests
{
    private static CreateDeliveryLotCommand Valid() => new(Guid.NewGuid(), "DELIVERY", Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 11, 22), 10m, "Orchard collection point");

    [Test]
    public void Validate_ValidRequest_Accepts()
    {
        Assert.That(new CreateDeliveryLotCommandValidator(TimeProvider.System).Validate(Valid()).IsValid, Is.True);
    }

    [TestCase("quantity-zero")]
    [TestCase("quantity-negative")]
    [TestCase("quantity-null")]
    [TestCase("supply-empty")]
    [TestCase("zone-empty")]
    [TestCase("quantity-scale")]
    [TestCase("quantity-overflow")]
    [TestCase("info-empty")]
    [TestCase("info-long")]
    [TestCase("code-long")]
    [TestCase("season-empty")]
    [TestCase("date-null")]
    [TestCase("harvest-null")]
    [TestCase("harvest-empty")]
    public void Validate_InvalidInput_ReturnsFieldError(string variant)
    {
        var request = Valid();
        request = variant switch
        {
            "quantity-zero" => request with { DeliveredQuantity = 0m },
            "quantity-negative" => request with { DeliveredQuantity = -1m },
            "quantity-null" => request with { DeliveredQuantity = null },
            "supply-empty" => request with { SupplyRequestItemId = Guid.Empty },
            "zone-empty" => request with { ZoneId = Guid.Empty },
            "quantity-scale" => request with { DeliveredQuantity = 1.00001m },
            "quantity-overflow" => request with { DeliveredQuantity = 100_000_000_000_000m },
            "info-empty" => request with { DeliveryInformation = " " },
            "info-long" => request with { DeliveryInformation = new string('a', 1001) },
            "code-long" => request with { LotCode = new string('a', 51) },
            "season-empty" => request with { CropSeasonId = Guid.Empty },
            "harvest-null" => request with { HarvestRecordId = null },
            "harvest-empty" => request with { HarvestRecordId = Guid.Empty },
            _ => request with { DeliveryDate = null }
        };
        var result = new CreateDeliveryLotCommandValidator(TimeProvider.System).Validate(request);
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.All(e => e.ErrorCode.StartsWith("DeliveryLot.Field.", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void Validate_DeliveryDateTomorrow_IsRefused()
    {
        var tomorrow = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System).AddDays(1);
        var result = new CreateDeliveryLotCommandValidator(TimeProvider.System).Validate(Valid() with { DeliveryDate = tomorrow });
        Assert.That(result.Errors.Select(e => e.ErrorCode), Is.EqualTo(["DeliveryLot.DeliveryDate.InFuture"]));
    }

    // AMENDMENT-v0.6 D6: a new lot always names its harvest record.
    [Test]
    public void Validate_MissingHarvestRecord_ReturnsFieldRequired()
    {
        var result = new CreateDeliveryLotCommandValidator(TimeProvider.System).Validate(Valid() with { HarvestRecordId = null });
        Assert.That(result.Errors.Select(e => (e.PropertyName, e.ErrorCode)),
            Is.EquivalentTo(((string, string)[])[("HarvestRecordId", "DeliveryLot.Field.Required")]));
    }
}
