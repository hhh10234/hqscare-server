using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.5 §6 (UC-088, GBR-122): amend an open output contract.
[TestFixture]
public class OutputContractAmendmentTests
{
    private static readonly DateOnly _day = new(2026, 12, 1);
    private static readonly Dictionary<Guid, ContractItemUsage> _unused = [];

    private static (OutputContract Contract, ContractItem Item) NewContract()
    {
        var contract = OutputContract.Create("HD-AMEND", "Buyer", _day, _day.AddMonths(2), "Notes").Value;
        var item = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 30000m, _day.AddDays(20), null, "A").Value;
        return (contract, item);
    }

    private static ContractItemAmendment Same(ContractItem i) => new(i.Id, i.FruitTypeId, i.VarietyId, i.UnitId, i.QualityCriteria,
        i.Grade, i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline);

    private static Result<ContractAmendmentChanges> Amend(OutputContract c, IReadOnlyList<ContractItemAmendment> items,
        IReadOnlyList<Guid>? removed = null, IReadOnlyDictionary<Guid, ContractItemUsage>? usage = null, string buyer = "Buyer",
        bool appendix = false) =>
        c.Amend(buyer, c.SigningDate, c.ExpiryDate, c.Notes, items, removed ?? [], usage ?? _unused, appendix);

    [Test]
    public void Amend_HeaderAndItems_AppliesAndReportsChanges()
    {
        var (contract, item) = NewContract();
        var newItem = new ContractItemAmendment(null, Guid.NewGuid(), null, Guid.NewGuid(), "Grade B", null, 50m, 20000m, _day.AddDays(30));
        var result = Amend(contract, [Same(item) with { RequiredQuantity = 120m, QualityCriteria = " Grade A+ " }, newItem], buyer: " New Buyer ");
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.HeaderChanged, Is.True);
            Assert.That(result.Value.ChangedItemIds, Is.EqualTo(new[] { item.Id }));
            Assert.That(result.Value.AddedItemIds, Has.Count.EqualTo(1));
            Assert.That(contract.BuyerName, Is.EqualTo("New Buyer"));
            Assert.That(item.RequiredQuantity, Is.EqualTo(120m));
            Assert.That(item.QualityCriteria, Is.EqualTo("Grade A+"));
            Assert.That(contract.ContractItems, Has.Count.EqualTo(2));
        });
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Amend_WhenAnyAdditionIsInvalid_LeavesAggregateUnchanged(bool invalidPrice, bool invalidFirst)
    {
        var (contract, item) = NewContract();
        var valid = Same(item) with { Id = null, Grade = "  New grade  " };
        var invalid = invalidPrice
            ? valid with { AgreedUnitPrice = -1m }
            : valid with { RequiredQuantity = 0m };
        var update = Same(item) with { RequiredQuantity = 120m };
        ContractItemAmendment[] inputs = invalidFirst ? [update, invalid, valid] : [update, valid, invalid];
        var expectedParamName = invalidPrice ? "agreedUnitPrice" : "requiredQuantity";

        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Amend(contract, inputs, buyer: "New Buyer"));

        Assert.Multiple(() =>
        {
            Assert.That(exception!.ParamName, Is.EqualTo(expectedParamName));
            Assert.That(contract.ContractItems.Select(line => line.Id), Is.EqualTo(new[] { item.Id }));
            Assert.That(contract.BuyerName, Is.EqualTo("Buyer"));
            Assert.That(contract.ContractCode, Is.EqualTo("HD-AMEND"));
            Assert.That(contract.SigningDate, Is.EqualTo(_day));
            Assert.That(contract.ExpiryDate, Is.EqualTo(_day.AddMonths(2)));
            Assert.That(contract.Notes, Is.EqualTo("Notes"));
            Assert.That(item.RequiredQuantity, Is.EqualTo(100m));
            Assert.That(contract.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public void Amend_NothingChanged_FailsNoChanges_UnlessAppendixAttached()
    {
        var (contract, item) = NewContract();
        Assert.That(Amend(contract, [Same(item)]).Error.Code, Is.EqualTo("OutputContract.NoChanges"));
        Assert.That(Amend(contract, [Same(item)], appendix: true).IsSuccess, Is.True);
    }

    [Test]
    public void Amend_RemoveUnusedItem_RemovesIt()
    {
        var (contract, item) = NewContract();
        var other = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade C", 10m, 1000m, _day.AddDays(10)).Value;
        var result = Amend(contract, [Same(item)], [other.Id]);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(contract.ContractItems.Select(i => i.Id), Is.EqualTo(new[] { item.Id }));
    }

    [Test]
    public void Amend_InUseItem_BlocksRemovalIdentityChangeAndEarlierDeadline()
    {
        var (contract, item) = NewContract();
        var usage = new Dictionary<Guid, ContractItemUsage> { [item.Id] = new(true, 0m, _day.AddDays(15)) };
        Assert.Multiple(() =>
        {
            Assert.That(Amend(contract, [new ContractItemAmendment(null, Guid.NewGuid(), null, Guid.NewGuid(), "X", null, 1m, 1m, _day)], [item.Id], usage).Error.Code,
                Is.EqualTo("ContractItem.InUse"));
            Assert.That(Amend(contract, [Same(item) with { UnitId = Guid.NewGuid() }], usage: usage).Error.Code, Is.EqualTo("ContractItem.InUse"));
            Assert.That(Amend(contract, [Same(item) with { DeliveryDeadline = _day.AddDays(14) }], usage: usage).Error.Code, Is.EqualTo("ContractItem.InUse"));
            Assert.That(item.DeliveryDeadline, Is.EqualTo(_day.AddDays(20)));
        });
        Assert.That(Amend(contract, [Same(item) with { DeliveryDeadline = _day.AddDays(15), AgreedUnitPrice = 31000m }], usage: usage).IsSuccess, Is.True);
    }

    [Test]
    public void Amend_RequiredBelowAccepted_Fails()
    {
        var (contract, item) = NewContract();
        var usage = new Dictionary<Guid, ContractItemUsage> { [item.Id] = new(true, 80m, null) };
        var error = Amend(contract, [Same(item) with { RequiredQuantity = 79m }], usage: usage).Error;
        Assert.That(error.Code, Is.EqualTo("ContractItem.RequiredBelowAccepted"));
        Assert.That(error.Description, Does.Contain($"'{item.Id}'").And.EndWith("accepted quantity 80."));
        Assert.That(Amend(contract, [Same(item) with { RequiredQuantity = 80m }], usage: usage).IsSuccess, Is.True);
    }

    [Test]
    public void Amend_UnknownItemOrEndedContract_Fails()
    {
        var (contract, item) = NewContract();
        Assert.That(Amend(contract, [Same(item) with { Id = Guid.NewGuid() }]).Error.Code, Is.EqualTo("ContractItem.NotFound"));
        Assert.That(Amend(contract, [Same(item)], [Guid.NewGuid()]).Error.Code, Is.EqualTo("ContractItem.NotFound"));
        contract.Cancel("Stop", false, DateTimeOffset.UtcNow);
        Assert.That(Amend(contract, [Same(item)], buyer: "Other").Error.Code, Is.EqualTo("OutputContract.ContractNotOpen"));
        Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Cancelled));
    }

    [Test]
    public void ContractAmendment_Create_TrimsReason()
    {
        var amendment = ContractAmendment.Create(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "  Buyer asked  ", "{}", "{}");
        Assert.That(amendment.Reason, Is.EqualTo("Buyer asked"));
        Assert.Throws<ArgumentException>(() => ContractAmendment.Create(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, new string('x', 501), "{}", "{}"));
    }
}
