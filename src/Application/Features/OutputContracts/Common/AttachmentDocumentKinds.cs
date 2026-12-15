using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OutputContracts.Common;

public static class AttachmentDocumentKinds
{
    public const string Commercial = "Commercial";
    public const string FinalDeliveryReceipt = "FinalDeliveryReceipt";
    public const string Amendment = "Amendment";

    public static string ToApi(DocumentKind kind) => kind switch
    {
        DocumentKind.ContractDocument => Commercial,
        DocumentKind.FinalDeliveryReceipt => FinalDeliveryReceipt,
        DocumentKind.ContractAmendment => Amendment,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Document kind is not a contract attachment kind.")
    };
}
