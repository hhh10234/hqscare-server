using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OutputContractCompletionTests
{
    private static readonly DateOnly _signing = new(2026, 11, 20);
    private static readonly DateOnly _handover = new(2026, 11, 19);

    private static (OutputContract Contract, ContractItem First, ContractItem Second) CreateContract()
    {
        var contractResult = OutputContract.Create("COMPLETE-TEST", "Test Buyer", _signing, _signing.AddMonths(1));
        Assert.That(contractResult.IsSuccess, Is.True);
        var contract = contractResult.Value;
        var first = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _signing.AddDays(5));
        var second = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _signing.AddDays(5));
        Assert.That(first.IsSuccess && second.IsSuccess, Is.True);
        return (contract, first.Value, second.Value);
    }

    private static void AssertUnchanged(OutputContract contract)
    {
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.HandoverDate, Is.Null);
            Assert.That(contract.FinalHandoverDocumentRef, Is.Null);
            Assert.That(contract.ContractItems.All(x => x.QuantityDeliveredToBuyer == 0), Is.True);
        });
    }

    [TestCase(null)]
    [TestCase("   ")]
    public void Complete_MissingFinalReference_Fails(string? reference)
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, reference,
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.FinalHandoverDocumentRequired));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_InvalidSecondItem_DoesNotPartiallyMutate()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 51m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.BuyerDeliveryExceedsAcceptedQuantity));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_MissingBuyerItem_LeavesAllItemsUnchanged()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_EmptyContract_Fails()
    {
        var created = OutputContract.Create("EMPTY", "Test Buyer", _signing, _signing.AddMonths(1));
        Assert.That(created.IsSuccess, Is.True);
        var contract = created.Value;
        var result = contract.Complete(_handover, "receipt-1", new Dictionary<Guid, decimal>(), new Dictionary<Guid, decimal>(), false,
            Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_ExtraBuyerItem_FailsAtomically()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m, [Guid.NewGuid()] = 0m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_NegativeSecondQuantity_FailsAtomically()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = -1m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_ExcessScale_FailsAtomically()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40.00001m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_PendingQcEvenWithEnoughAccepted_DoesNotMutate()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, true, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_InsufficientAcceptedSecondItem_DoesNotMutateFirstItem()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 49m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_UnknownBuyerItemWithMatchingCount_DoesNotMutate()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [Guid.NewGuid()] = 40m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_OverflowBuyerQuantity_DoesNotMutate()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 100_000_000_000_000m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertUnchanged(contract);
    }

    [Test]
    public void Complete_SecondAttempt_PreservesOriginalFinalHandover()
    {
        var (contract, first, second) = CreateContract();
        var accepted = new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m };
        Assert.That(contract.Complete(_handover, "receipt-1",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m }, accepted, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch).IsSuccess, Is.True);
        var repeated = contract.Complete(_handover.AddDays(1), "receipt-2",
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, accepted, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(repeated.IsFailure, Is.True);
        Assert.That(repeated.Error, Is.EqualTo(OutputContractErrors.ContractAlreadyCompleted));
        Assert.That(repeated.Error.Type, Is.EqualTo(HQSCare.Domain.Common.ErrorType.Conflict));
        Assert.Multiple(() =>
        {
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo("receipt-1"));
            Assert.That(contract.HandoverDate, Is.EqualTo(_handover));
            Assert.That(first.QuantityDeliveredToBuyer, Is.EqualTo(80m));
            Assert.That(second.QuantityDeliveredToBuyer, Is.EqualTo(40m));
        });
    }

    [Test]
    public void Complete_ValidBackfill_SetsAllValues()
    {
        var (contract, first, second) = CreateContract();
        var result = contract.Complete(_handover, " receipt-1 ",
            new Dictionary<Guid, decimal> { [first.Id] = 80m, [second.Id] = 40m },
            new Dictionary<Guid, decimal> { [first.Id] = 100m, [second.Id] = 50m }, false, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(contract.HandoverDate, Is.EqualTo(_handover));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo("receipt-1"));
            Assert.That(first.QuantityDeliveredToBuyer, Is.EqualTo(80m));
            Assert.That(second.QuantityDeliveredToBuyer, Is.EqualTo(40m));
        });
    }
}
