using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OutputContractClosureTests
{
    private static readonly DateOnly _signing = new(2026, 11, 20);
    private static readonly DateOnly _handover = new(2026, 11, 28);
    private static readonly DateTimeOffset _now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);
    private const string Reason = "Buyer reduced the agreement";

    private static (OutputContract Contract, ContractItem First, ContractItem Second) CreateContract()
    {
        var contract = OutputContract.Create("CLOSE-TEST", "Test Buyer", _signing, _signing.AddMonths(1)).Value;
        var first = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _signing.AddDays(5));
        var second = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _signing.AddDays(5));
        Assert.That(first.IsSuccess && second.IsSuccess, Is.True);
        return (contract, first.Value, second.Value);
    }

    private static Dictionary<Guid, decimal> Lines(ContractItem first, decimal a, ContractItem second, decimal b) =>
        new() { [first.Id] = a, [second.Id] = b };

    private static void AssertStillOpen(OutputContract contract)
    {
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.ClosureReason, Is.Null);
            Assert.That(contract.ClosedAt, Is.Null);
            Assert.That(contract.HandoverDate, Is.Null);
            Assert.That(contract.ContractItems.All(x => x.QuantityDeliveredToBuyer == 0), Is.True);
        });
    }

    [Test]
    public void CloseShort_WithinAcceptedQuantities_ClosesShortAndRecordsHandover()
    {
        var (contract, first, second) = CreateContract();
        var primary = Guid.NewGuid();

        var result = contract.CloseShort(_handover, "  " + Reason + "  ", Lines(first, 60m, second, 50m),
            Lines(first, 60m, second, 50m), hasPendingLots: false, primary, _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(contract.ClosureReason, Is.EqualTo(Reason));
            Assert.That(contract.ClosedAt, Is.EqualTo(_now));
            Assert.That(contract.HandoverDate, Is.EqualTo(_handover));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.EqualTo(primary));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo(primary.ToString("D")));
            Assert.That(contract.CompletedAt, Is.Null);
            Assert.That(first.QuantityDeliveredToBuyer, Is.EqualTo(60m));
            Assert.That(second.QuantityDeliveredToBuyer, Is.EqualTo(50m));
        });
    }

    [Test]
    public void CloseShort_ZeroBuyerQuantitiesWithoutDocument_Succeeds()
    {
        var (contract, first, second) = CreateContract();

        var result = contract.CloseShort(_handover, Reason, Lines(first, 0m, second, 0m),
            new Dictionary<Guid, decimal>(), hasPendingLots: false, primaryFinalAttachmentId: null, _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
            Assert.That(contract.FinalHandoverDocumentRef, Is.Null);
        });
    }

    [Test]
    public void CloseShort_BuyerQuantityAboveAccepted_FailsWithoutChanges()
    {
        var (contract, first, second) = CreateContract();

        var result = contract.CloseShort(_handover, Reason, Lines(first, 61m, second, 10m),
            Lines(first, 60m, second, 50m), hasPendingLots: false, null, _now);

        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.BuyerDeliveryExceedsAcceptedQuantity));
        AssertStillOpen(contract);
    }

    [Test]
    public void CloseShort_LotAwaitingInspection_FailsWithoutChanges()
    {
        var (contract, first, second) = CreateContract();

        var result = contract.CloseShort(_handover, Reason, Lines(first, 0m, second, 0m),
            Lines(first, 60m, second, 50m), hasPendingLots: true, null, _now);

        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.DeliveryLotAwaitingInspection));
        AssertStillOpen(contract);
    }

    [Test]
    public void CloseShort_LinesNotCoveringEveryItem_FailsWithoutChanges()
    {
        var (contract, first, _) = CreateContract();

        var result = contract.CloseShort(_handover, Reason, new Dictionary<Guid, decimal> { [first.Id] = 10m, [Guid.NewGuid()] = 0m },
            new Dictionary<Guid, decimal> { [first.Id] = 60m }, hasPendingLots: false, null, _now);

        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.BuyerDeliveriesMismatch));
        AssertStillOpen(contract);
    }

    [Test]
    public void Cancel_WithoutDeliveryLots_CancelsWithReason()
    {
        var (contract, _, _) = CreateContract();

        var result = contract.Cancel(Reason, hasDeliveryLots: false, _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Cancelled));
            Assert.That(contract.ClosureReason, Is.EqualTo(Reason));
            Assert.That(contract.ClosedAt, Is.EqualTo(_now));
            Assert.That(contract.HandoverDate, Is.Null);
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
        });
    }

    [Test]
    public void Cancel_WithDeliveryLots_FailsWithoutChanges()
    {
        var (contract, _, _) = CreateContract();

        var result = contract.Cancel(Reason, hasDeliveryLots: true, _now);

        Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractHasDeliveryLots));
        AssertStillOpen(contract);
    }

    [Test]
    public void EndedContract_RejectsCloseCancelAndNewItems_WithStatusSpecificError()
    {
        var (closed, first, second) = CreateContract();
        Assert.That(closed.CloseShort(_handover, Reason, Lines(first, 0m, second, 0m), new Dictionary<Guid, decimal>(), false, null, _now).IsSuccess,
            Is.True);
        var (cancelled, _, _) = CreateContract();
        Assert.That(cancelled.Cancel(Reason, false, _now).IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            foreach (var contract in new[] { closed, cancelled })
            {
                Assert.That(contract.Cancel(Reason, false, _now).Error, Is.EqualTo(OutputContractErrors.ContractNotOpen));
                Assert.That(contract.CloseShort(_handover, Reason, new Dictionary<Guid, decimal>(), new Dictionary<Guid, decimal>(), false, null, _now).Error,
                    Is.EqualTo(OutputContractErrors.ContractNotOpen));
                Assert.That(contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade C", 1m, 1m, _signing.AddDays(5)).Error,
                    Is.EqualTo(OutputContractErrors.ContractNotOpen));
                Assert.That(contract.Complete(_handover, "receipt", new Dictionary<Guid, decimal>(), new Dictionary<Guid, decimal>(), false,
                    Guid.NewGuid(), _now).Error, Is.EqualTo(OutputContractErrors.ContractNotOpen));
            }
        });
    }

    [TestCase(OutputContractStatus.Completed, OutputContractErrors.ContractAlreadyCompletedCode)]
    [TestCase(OutputContractStatus.ClosedShort, OutputContractErrors.ContractNotOpenCode)]
    [TestCase(OutputContractStatus.Cancelled, OutputContractErrors.ContractNotOpenCode)]
    public void NotOpen_MapsEndedStatusToItsError(OutputContractStatus status, string expectedCode)
    {
        Assert.That(OutputContract.NotOpenError(status).Code, Is.EqualTo(expectedCode));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SupplyRequestClose_DraftOrPublished_ClosesWithReason(bool published)
    {
        var request = OrchardSupplyRequest.Create(Guid.NewGuid(), "REQ-CLOSE").Value;
        if (published)
        {
            Assert.That(request.Publish(_signing).IsSuccess, Is.True);
        }

        var result = request.Close(Reason, _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(request.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(request.ClosureReason, Is.EqualTo(Reason));
            Assert.That(request.ClosedAt, Is.EqualTo(_now));
            Assert.That(request.Close(Reason, _now).Error, Is.EqualTo(OrchardSupplyRequestErrors.InvalidStatusTransition));
            Assert.That(request.Publish(_signing).Error, Is.EqualTo(OrchardSupplyRequestErrors.InvalidStatusTransition));
        });
    }

    [Test]
    public void SupplementaryRequestClose_Open_ClosesOnceOnly()
    {
        var request = SupplementaryRequest.Create(Guid.NewGuid(), Guid.NewGuid(), 10m, _signing, _signing.AddDays(5), 60m, 100m,
            "Deliver to the cooperative warehouse").Value;

        var first = request.Close(_now);
        var second = request.Close(_now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(first.IsSuccess, Is.True);
            Assert.That(request.Status, Is.EqualTo(SupplementaryRequestStatus.Closed));
            Assert.That(request.ClosedAt, Is.EqualTo(_now));
            Assert.That(second.Error, Is.EqualTo(SupplementaryRequestErrors.AlreadyClosed));
        });
    }
}
