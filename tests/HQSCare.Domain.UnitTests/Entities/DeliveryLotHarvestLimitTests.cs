using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// GBR-133 with AMENDMENT-v0.6 F1: the lot is converted to kg through the item's mass unit and must fit what is left of the harvest.
[TestFixture]
public class DeliveryLotHarvestLimitTests
{
    [TestCase("KG", 400, 600, null)]
    [TestCase("KG", 400.0001, 600, "DeliveryLot.ExceedsHarvestRemaining")]
    [TestCase("ta", 4, 600, null)]
    [TestCase("TA", 4.0001, 600, "DeliveryLot.ExceedsHarvestRemaining")]
    [TestCase("TAN", 1, 0, null)]
    [TestCase("TAN", 1, 0.0001, "DeliveryLot.ExceedsHarvestRemaining")]
    [TestCase("BOX", 1, 0, "DeliveryLot.HarvestUnitMismatch")]
    [TestCase(null, 1, 0, "DeliveryLot.HarvestUnitMismatch")]
    public void CheckHarvestRemaining_ComparesKilograms(string? unitCode, decimal quantity, decimal usedByOthers, string? code)
    {
        var result = DeliveryLot.CheckHarvestRemaining(1_000m, unitCode, quantity, usedByOthers);
        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
    }
}
