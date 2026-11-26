using HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.DeliveryLots;

[TestFixture]
public class CreateDeliveryLotCommandValidatorTests
{
    private static CreateDeliveryLotCommand Valid() => new(Guid.NewGuid(), "DELIVERY", Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), null, null, new DateOnly(2026, 11, 22), 10m, "Orchard collection point");

    [Test]
    public void Validate_ValidRequest_Accepts()
    {
        Assert.That(new CreateDeliveryLotCommandValidator().Validate(Valid()).IsValid, Is.True);
    }

    [TestCase("quantity-zero")]
    [TestCase("quantity-scale")]
    [TestCase("quantity-overflow")]
    [TestCase("info-empty")]
    [TestCase("info-long")]
    [TestCase("code-long")]
    [TestCase("season-empty")]
    [TestCase("date-null")]
    public void Validate_InvalidInput_ReturnsFieldError(string variant)
    {
        var request = Valid();
        request = variant switch
        {
            "quantity-zero" => request with { DeliveredQuantity = 0m },
            "quantity-scale" => request with { DeliveredQuantity = 1.00001m },
            "quantity-overflow" => request with { DeliveredQuantity = 100_000_000_000_000m },
            "info-empty" => request with { DeliveryInformation = " " },
            "info-long" => request with { DeliveryInformation = new string('a', 1001) },
            "code-long" => request with { LotCode = new string('a', 51) },
            "season-empty" => request with { CropSeasonId = Guid.Empty },
            _ => request with { DeliveryDate = null }
        };
        var result = new CreateDeliveryLotCommandValidator().Validate(request);
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.All(e => e.ErrorCode.StartsWith("DeliveryLot.Field.", StringComparison.Ordinal)), Is.True);
    }
}
