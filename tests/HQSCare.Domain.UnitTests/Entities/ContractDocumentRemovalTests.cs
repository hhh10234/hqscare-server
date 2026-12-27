using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// GBR-156: which documents may leave a contract, and until when.
[TestFixture]
public sealed class ContractDocumentRemovalTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 24, 3, 0, 0, TimeSpan.Zero);

    private static OutputContract Contract() =>
        OutputContract.Create("HD-01", "Buyer", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31)).Value;

    private static Attachment Document(DocumentKind kind) =>
        Attachment.Create("OutputContract", Guid.NewGuid(), FileType.Document, kind, "key", "file.pdf", "application/pdf", 10, Guid.NewGuid(), ActorType.User, _now);

    [TestCase(DocumentKind.ContractDocument, true)]
    [TestCase(DocumentKind.ContractAmendment, true)]
    [TestCase(DocumentKind.BuyerShipmentDocument, true)]
    [TestCase(DocumentKind.FinalDeliveryReceipt, false)]
    [TestCase(DocumentKind.SettlementPaymentReceipt, false)]
    public void Create_AllowsOnlyWorkingDocuments(DocumentKind kind, bool allowed)
    {
        var result = ContractDocumentRemoval.Create(Contract(), Document(kind), Guid.NewGuid(), _now, " Wrong file ");
        Assert.That(result.IsSuccess, Is.EqualTo(allowed));
        Assert.That(allowed ? result.Value.Reason : result.Error.Code, Is.EqualTo(allowed ? "Wrong file" : AttachmentErrors.RemovalNotAllowedCode));
    }

    [Test]
    public void Create_OnAnEndedContract_Fails()
    {
        var contract = Contract();
        contract.Cancel("Buyer left", false, _now);
        Assert.That(ContractDocumentRemoval.Create(contract, Document(DocumentKind.ContractDocument), Guid.NewGuid(), _now, "Wrong file").Error,
            Is.EqualTo(OutputContractErrors.ContractNotOpen));
    }

    [Test]
    public void ReplaceWith_TheSameFile_IsRefused()
    {
        var document = Document(DocumentKind.ContractDocument);
        var removal = ContractDocumentRemoval.Create(Contract(), document, Guid.NewGuid(), _now, "Wrong file").Value;
        Assert.Throws<ArgumentException>(() => removal.ReplaceWith(document.Id));
        var right = Guid.NewGuid();
        removal.ReplaceWith(right);
        Assert.That(removal.ReplacementAttachmentId, Is.EqualTo(right));
    }
}
