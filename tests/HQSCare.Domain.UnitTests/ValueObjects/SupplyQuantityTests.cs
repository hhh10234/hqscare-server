using HQSCare.Domain.ValueObjects;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ValueObjects;

public sealed class SupplyQuantityTests
{
    [TestCase("KG", "10.25", true)]
    [TestCase("KG", "10.255", false)]
    [TestCase("TA", "1.25", true)]
    [TestCase("TA", "1.255", false)]
    [TestCase(" tan ", "1.234", true)]
    [TestCase("TAN", "1.2345", false)]
    [TestCase("BOX", "1.255", false)]
    public void HasValidScale_ByUnit_IsExactToOneKilogramForTonnes(string unitCode, string quantity, bool expected) =>
        Assert.That(SupplyQuantity.HasValidScale(Parse(quantity), unitCode), Is.EqualTo(expected));

    [TestCase("1.234", true)]
    [TestCase("1.2345", false)]
    [TestCase("1.2000", true)]
    public void HasValidScale_UnitUnknown_AllowsTheTonneScale(string quantity, bool expected) =>
        Assert.That(SupplyQuantity.HasValidScale(Parse(quantity)), Is.EqualTo(expected));

    private static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
