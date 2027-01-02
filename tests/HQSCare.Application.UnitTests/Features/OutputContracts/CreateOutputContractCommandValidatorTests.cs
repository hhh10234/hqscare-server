using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

[TestFixture]
public class CreateOutputContractCommandValidatorTests
{
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 16, 17, 0, 0, TimeSpan.Zero);
    }

    private static CreateOutputContractCommand Valid() => new()
    {
        ContractCode = "TEST-CONTRACT", BuyerName = "Test Buyer", SigningDate = new DateOnly(2026, 11, 16),
        ExpiryDate = new DateOnly(2026, 12, 1),
        Items = [new CreateOutputContractItem(Guid.NewGuid(), null, Guid.NewGuid(), "Grade A", null,
            1m, 0m, new DateOnly(2026, 11, 17))]
    };

    [Test]
    public void Validate_ValidTodayVietnam_AllowsZeroPrice()
    {
        var result = new CreateOutputContractCommandValidator(new FixedClock()).Validate(Valid());
        Assert.That(result.IsValid, Is.True);
    }

    [TestCase("code", "OutputContract.ContractCode.Required")]
    [TestCase("buyer", "OutputContract.BuyerName.Required")]
    [TestCase("code-long", "OutputContract.ContractCode.TooLong")]
    [TestCase("buyer-long", "OutputContract.BuyerName.TooLong")]
    [TestCase("items", "OutputContract.Items.Required")]
    [TestCase("signing", "OutputContract.SigningDate.Required")]
    [TestCase("expiry", "OutputContract.ExpiryDate.Required")]
    [TestCase("signing-future", "OutputContract.SigningDate.InFuture")]
    [TestCase("expiry-before", "OutputContract.ExpiryDate.PrecedesSigning")]
    [TestCase("deadline", "OutputContract.DeliveryDeadline.InPast")]
    [TestCase("quantity", "OutputContract.Items.InvalidValue")]
    [TestCase("price-scale", "OutputContract.Items.InvalidValue")]
    [TestCase("criteria", "OutputContract.Items.RequiredField")]
    [TestCase("unit", "OutputContract.Items.RequiredField")]
    [TestCase("fruit", "OutputContract.Items.RequiredField")]
    public void Validate_InvalidField_ReturnsPinnedCode(string variant, string code)
    {
        var command = Valid();
        command = variant switch
        {
            "code" => command with { ContractCode = " " },
            "buyer" => command with { BuyerName = " " },
            "code-long" => command with { ContractCode = new string('C', 51) },
            "buyer-long" => command with { BuyerName = new string('B', 201) },
            "items" => command with { Items = [] },
            "signing" => command with { SigningDate = null },
            "expiry" => command with { ExpiryDate = null },
            "signing-future" => command with { SigningDate = new DateOnly(2026, 11, 18), ExpiryDate = new DateOnly(2027, 11, 18) },
            "expiry-before" => command with { ExpiryDate = new DateOnly(2026, 11, 15) },
            "deadline" => command with { Items = [command.Items[0] with { DeliveryDeadline = new DateOnly(2026, 11, 16) }] },
            "quantity" => command with { Items = [command.Items[0] with { RequiredQuantity = 0m }] },
            "price-scale" => command with { Items = [command.Items[0] with { AgreedUnitPrice = 1.001m }] },
            "criteria" => command with { Items = [command.Items[0] with { QualityCriteria = " " }] },
            "unit" => command with { Items = [command.Items[0] with { UnitId = Guid.Empty }] },
            _ => command with { Items = [command.Items[0] with { FruitTypeId = null }] }
        };
        var result = new CreateOutputContractCommandValidator(new FixedClock()).Validate(command);
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.Select(x => x.ErrorCode), Does.Contain(code));
    }

    [Test]
    public void Validate_UploadMapWithoutIds_ReturnsFailure()
    {
        var result = new CreateOutputContractCommandValidator(new FixedClock()).Validate(Valid() with
        {
            UploadRowVersions = new Dictionary<string, string> { [Guid.NewGuid().ToString("D")] = "AAAAAAAAAAA=" }
        });
        Assert.That(result.Errors.Select(x => x.ErrorCode), Does.Contain("OutputContract.UploadRowVersions.InvalidValue"));
    }
}
