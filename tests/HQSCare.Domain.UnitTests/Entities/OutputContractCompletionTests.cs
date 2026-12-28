using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// GBR-32, GBR-147 (AMENDMENT-v0.9 §4): completion depends on the net shipped quantity of every item within tolerance.
[TestFixture]
public class OutputContractCompletionTests
{
    private static readonly DateOnly _signing = new(2026, 11, 20);
    private static readonly DateOnly _handover = new(2026, 11, 19);

    private static (OutputContract Contract, ContractItem First, ContractItem Second) CreateContract(decimal shippedFirst = 100m, decimal shippedSecond = 50m,
        decimal tolerance = 0m)
    {
        var contract = OutputContract.Create("COMPLETE-TEST", "Test Buyer", _signing, _signing.AddMonths(1)).Value;
        var first = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _signing.AddDays(5), tolerancePercent: tolerance).Value;
        var second = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _signing.AddDays(5)).Value;
        if (shippedFirst > 0m)
        {
            first.RecordShipment(shippedFirst);
        }
        if (shippedSecond > 0m)
        {
            second.RecordShipment(shippedSecond);
        }
        return (contract, first, second);
    }

    private static HQSCare.Domain.Common.Result Complete(OutputContract contract, string? reference = "receipt-1", bool hasPendingLots = false, DateOnly? date = null) =>
        contract.Complete(date ?? _handover, reference, hasPendingLots, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

    private static void AssertStillOpen(OutputContract contract)
    {
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.HandoverDate, Is.Null);
            Assert.That(contract.FinalHandoverDocumentRef, Is.Null);
        });
    }

    [TestCase(null)]
    [TestCase("   ")]
    public void Complete_MissingFinalReference_Fails(string? reference)
    {
        var (contract, _, _) = CreateContract();
        Assert.That(Complete(contract, reference).Error, Is.EqualTo(OutputContractErrors.FinalHandoverDocumentRequired));
        AssertStillOpen(contract);
    }

    [Test]
    public void Complete_EmptyContract_Fails()
    {
        var contract = OutputContract.Create("EMPTY", "Test Buyer", _signing, _signing.AddMonths(1)).Value;
        Assert.That(Complete(contract).Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertStillOpen(contract);
    }

    [Test]
    public void Complete_LotAwaitingInspectionEvenWhenShippedInFull_Fails()
    {
        var (contract, _, _) = CreateContract();
        Assert.That(Complete(contract, hasPendingLots: true).Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertStillOpen(contract);
    }

    // Tolerance 5% on 100: 95 is enough, 94.9999 is not. The second item has no tolerance and is shipped in full.
    [TestCase(100, 0, 100, true)]
    [TestCase(100, 0, 99.9999, false)]
    [TestCase(100, 5, 95, true)]
    [TestCase(100, 5, 94.9999, false)]
    public void Complete_FirstItemAgainstTolerance(decimal required, decimal tolerance, decimal shipped, bool completes)
    {
        var (contract, first, _) = CreateContract(shipped, 50m, tolerance);
        Assert.That(first.RequiredQuantity, Is.EqualTo(required));
        var result = Complete(contract);
        Assert.That(result.IsSuccess, Is.EqualTo(completes));
        if (!completes)
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
            AssertStillOpen(contract);
        }
    }

    [Test]
    public void Complete_OneItemShort_IsNotOffsetByAnother()
    {
        var (contract, _, _) = CreateContract(shippedFirst: 200m, shippedSecond: 49m);
        Assert.That(Complete(contract).Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        AssertStillOpen(contract);
    }

    [Test]
    public void Complete_AfterBuyerReturn_NeedsReplacementFirst()
    {
        var (contract, first, _) = CreateContract();
        first.RecordReturn(10m);
        Assert.That(Complete(contract).Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
        first.RecordShipment(10m);
        Assert.That(Complete(contract).IsSuccess, Is.True);
    }

    [Test]
    public void Complete_SecondAttempt_PreservesOriginalFinalHandover()
    {
        var (contract, _, _) = CreateContract();
        Assert.That(Complete(contract).IsSuccess, Is.True);
        var repeated = Complete(contract, "receipt-2", date: _handover.AddDays(1));
        Assert.That(repeated.Error, Is.EqualTo(OutputContractErrors.ContractAlreadyCompleted));
        Assert.That(repeated.Error.Type, Is.EqualTo(HQSCare.Domain.Common.ErrorType.Conflict));
        Assert.Multiple(() =>
        {
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo("receipt-1"));
            Assert.That(contract.HandoverDate, Is.EqualTo(_handover));
        });
    }

    [Test]
    public void Complete_Valid_KeepsShippedQuantitiesAndRecordsEnd()
    {
        var (contract, first, second) = CreateContract();
        Assert.That(Complete(contract, " receipt-1 ").IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(contract.HandoverDate, Is.EqualTo(_handover));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo("receipt-1"));
            Assert.That(contract.DeliveryEndedAt, Is.EqualTo(DateTimeOffset.UnixEpoch));
            Assert.That(first.QuantityDeliveredToBuyer, Is.EqualTo(100m));
            Assert.That(second.QuantityDeliveredToBuyer, Is.EqualTo(50m));
        });
    }
}
