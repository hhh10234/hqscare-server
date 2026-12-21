using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Application.Features.Units.Commands.CreateUnit;
using HQSCare.Application.Features.Units.Commands.CreateUnitByName;
using HQSCare.Application.Features.Units.Commands.UpdateUnit;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Application.Features.Units.Queries.GetUnitNameOptions;
using HQSCare.Application.Features.Units.Queries.GetUnitsPaged;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputProducts;

[TestFixture]
public sealed class ProductUnitLinkValidatorTests
{
    [TestCase("missing")]
    [TestCase("empty")]
    [TestCase("pending")]
    [TestCase("nullItem")]
    [TestCase("emptyId")]
    [TestCase("duplicate")]
    [TestCase("stock")]
    [TestCase("purchase")]
    [TestCase("default")]
    public void Validate_LinkShape_AppliesToAllFiveWrites(string scenario)
    {
        var id = scenario == "emptyId" ? Guid.Empty : Guid.NewGuid();
        var link = new InputProductLinkRequest(id, scenario == "stock" ? null : false,
            scenario == "purchase" ? null : false, null, scenario == "default" ? null : false);
        InputProductLinkRequest[]? products = scenario switch
        {
            "missing" => null,
            "empty" => [],
            "nullItem" => [null!],
            "duplicate" => [link, link with { IsStockUnit = true, ConversionFactor = 1m }],
            _ => [link]
        };
        var units = products?.Select(x => x is null ? null! :
            new UnitLinkRequest(x.InputProductId, x.IsStockUnit, x.IsPurchaseUnit, x.ConversionFactor, x.IsDefaultPurchase)).ToArray();
        var valid = scenario is "missing" or "empty" or "pending";
        var root = Guid.NewGuid();
        Assert.Multiple(() =>
        {
            Assert.That(new CreateUnitCommandValidator().Validate(
                new CreateUnitCommand("KG", "Kilogram", null, products)).IsValid, Is.EqualTo(valid));
            Assert.That(new CreateUnitByNameCommandValidator().Validate(
                new CreateUnitByNameCommand("Kilogram", null, products)).IsValid, Is.EqualTo(valid));
            Assert.That(new UpdateUnitCommandValidator().Validate(
                new UpdateUnitCommand(root, "Kilogram", null, new byte[8], products)).IsValid, Is.EqualTo(valid));
            Assert.That(new CreateInputProductCommandValidator().Validate(
                new CreateInputProductCommand("Feed", "Food", "Bag", null, null, null, UnitLinks: units)).IsValid, Is.EqualTo(valid));
            Assert.That(new UpdateInputProductCommandValidator().Validate(
                new UpdateInputProductCommand(root, "Feed", "Food", "Bag", null, null, null, new byte[8], UnitLinks: units)).IsValid,
                Is.EqualTo(valid));
        });
    }

    [Test]
    public void Validate_EmptyProductFilter_RejectsBothLists()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new GetUnitsPagedQueryValidator().Validate(
                new GetUnitsPagedQuery(InputProductId: Guid.Empty)).IsValid, Is.False);
            Assert.That(new GetUnitNameOptionsQueryValidator().Validate(
                new GetUnitNameOptionsQuery(InputProductId: Guid.Empty)).IsValid, Is.False);
        });
    }
}
