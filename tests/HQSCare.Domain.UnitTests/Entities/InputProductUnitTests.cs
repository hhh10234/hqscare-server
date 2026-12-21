using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class InputProductUnitTests
{
    [TestCase(false, false, null, false, true)]
    [TestCase(false, false, "1", false, false)]
    [TestCase(true, false, "1", true, false)]
    [TestCase(true, true, "1", true, true)]
    [TestCase(true, false, "2", false, false)]
    [TestCase(false, true, null, false, false)]
    [TestCase(false, true, "0", false, false)]
    [TestCase(false, true, "-1", false, false)]
    [TestCase(false, true, "0.00001", false, false)]
    [TestCase(false, true, "99999999999999.9999", false, true)]
    [TestCase(false, true, "100000000000000", false, false)]
    public void Create_RoleAndFactor_EnforcesStorageAndBusinessRules(
        bool stock, bool purchase, string? factor, bool preferred, bool valid)
    {
        var result = InputProductUnit.Create(Guid.NewGuid(), Guid.NewGuid(), stock, purchase,
            factor is null ? null : decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture), preferred);
        Assert.That(result.IsSuccess, Is.EqualTo(valid));
    }

    [Test]
    public void Validate_Replacement_RequiresOneStockAndAtMostOneDefault()
    {
        var product = Guid.NewGuid();
        var stock = Link(true, false);
        var bag = Link(false, true);
        var other = Link(false, true);
        var pending = Link(false, false);
        Assert.Multiple(() =>
        {
            Assert.That(InputProductUnitRules.Validate([]).IsSuccess, Is.True);
            Assert.That(InputProductUnitRules.Validate([pending]).IsSuccess, Is.True);
            Assert.That(InputProductUnitRules.Validate([stock, bag, pending]).IsSuccess, Is.True);
            Assert.That(InputProductUnitRules.Validate([bag]).Error, Is.EqualTo(ProductUnitErrors.InvalidConfiguration));
            Assert.That(InputProductUnitRules.Validate([stock, Link(true, false)]).IsFailure, Is.True);
            Assert.That(InputProductUnitRules.Validate([stock, bag, other]).IsFailure, Is.True);
            Assert.That(InputProductUnitRules.Validate([pending, pending]).IsFailure, Is.True);
        });

        InputProductUnit Link(bool isStock, bool purchase)
        {
            var result = InputProductUnit.Create(product, Guid.NewGuid(), isStock, purchase,
                isStock ? 1m : purchase ? 25m : null, purchase);
            Assert.That(result.IsSuccess, Is.True);
            return result.Value;
        }
    }
}
