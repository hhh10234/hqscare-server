using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class OutputContractCompletionMetadataTests
{
    private static readonly DateOnly _signing = new(2026, 11, 20);
    private static readonly DateTimeOffset _completedAt = new(2026, 11, 26, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid _primary = Guid.NewGuid();

    private static (OutputContract Contract, ContractItem First, ContractItem Second) CreateContract()
    {
        var contract = OutputContract.Create("META-TEST", "Test Buyer", _signing, _signing.AddMonths(1)).Value;
        var first = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _signing.AddDays(5)).Value;
        var second = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _signing.AddDays(5)).Value;
        first.RecordShipment(100m);
        second.RecordShipment(50m);
        return (contract, first, second);
    }

    [Test]
    public void Complete_Valid_RecordsCompletionInstantAndPrimaryAttachment()
    {
        var (contract, first, second) = CreateContract();

        var result = contract.Complete(_signing.AddDays(-1), _primary.ToString("D"), false, _primary, _completedAt);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(contract.CompletedAt, Is.EqualTo(_completedAt));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.EqualTo(_primary));
            Assert.That(contract.FinalHandoverDocumentRef, Is.EqualTo(_primary.ToString("D")));
            Assert.That(contract.HandoverDate, Is.EqualTo(_signing.AddDays(-1)), "A handover before signing is not blocked (A36).");
            Assert.That(first.QuantityDeliveredToBuyer, Is.EqualTo(100m));
            Assert.That(second.QuantityDeliveredToBuyer, Is.EqualTo(50m));
        });
    }

    [Test]
    public void Complete_EmptyPrimaryAttachment_FailsWithFinalHandoverDocumentRequired()
    {
        var (contract, _, _) = CreateContract();

        var result = contract.Complete(_signing, "receipt-1", false, Guid.Empty, _completedAt);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.FinalHandoverDocumentRequired));
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.CompletedAt, Is.Null);
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
        });
    }

    [TestCase("short")]
    [TestCase("pending")]
    public void Complete_WhenConditionsFail_LeavesCompletionMetadataEmpty(string variant)
    {
        var (contract, first, _) = CreateContract();
        if (variant == "short")
        {
            first.RecordReturn(1m);
        }

        var result = contract.Complete(_signing, _primary.ToString("D"), variant == "pending", _primary, _completedAt);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
            Assert.That(contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(contract.CompletedAt, Is.Null);
            Assert.That(contract.PrimaryFinalAttachmentId, Is.Null);
        });
    }

    [Test]
    public void Complete_Twice_SecondFailsAndKeepsFirstCompletion()
    {
        var (contract, _, _) = CreateContract();
        Assert.That(contract.Complete(_signing, _primary.ToString("D"), false, _primary, _completedAt).IsSuccess, Is.True);

        var repeated = contract.Complete(_signing, Guid.NewGuid().ToString("D"), false, Guid.NewGuid(), _completedAt.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(repeated.Error, Is.EqualTo(OutputContractErrors.ContractAlreadyCompleted));
            Assert.That(contract.CompletedAt, Is.EqualTo(_completedAt));
            Assert.That(contract.PrimaryFinalAttachmentId, Is.EqualTo(_primary));
        });
    }
}
