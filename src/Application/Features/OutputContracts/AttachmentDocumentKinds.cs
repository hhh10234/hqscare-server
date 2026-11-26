using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OutputContracts;

public static class AttachmentDocumentKinds
{
    public const string Commercial = "Commercial";
    public const string FinalDeliveryReceipt = "FinalDeliveryReceipt";

    public static string ToApi(DocumentKind kind) => kind switch
    {
        DocumentKind.ContractDocument => Commercial,
        DocumentKind.FinalDeliveryReceipt => FinalDeliveryReceipt,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Document kind is not a contract attachment kind.")
    };
}
