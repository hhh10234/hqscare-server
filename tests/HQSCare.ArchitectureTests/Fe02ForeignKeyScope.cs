using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace HQSCare.ArchitectureTests;

internal static class Fe02ForeignKeyScope
{
    public static readonly (string Name, string Child, string Column, string Parent, string Key, DeleteBehavior Action)[] Expected =
    [
        ("FK_StagedUploads_Users_UploadedBy", "StagedUploads", "UploadedBy", "Users", "Id", DeleteBehavior.Restrict),
        ("FK_StagedUploads_OutputContracts_TargetContractId", "StagedUploads", "TargetContractId", "OutputContracts", "Id", DeleteBehavior.Restrict),
        ("FK_StagedUploads_Attachments_AttachmentId", "StagedUploads", "AttachmentId", "Attachments", "Id", DeleteBehavior.Restrict),
        ("FK_Fe02NotificationJobs_Users_OriginalActorId", "Fe02NotificationJobs", "OriginalActorId", "Users", "Id", DeleteBehavior.Restrict),
        ("FK_Fe02NotificationRecipients_Fe02NotificationJobs_EventId", "Fe02NotificationRecipients", "EventId", "Fe02NotificationJobs", "EventId", DeleteBehavior.Restrict),
        ("FK_Fe02NotificationRecipients_Users_RecipientId", "Fe02NotificationRecipients", "RecipientId", "Users", "Id", DeleteBehavior.Restrict),
        ("FK_Fe02NotificationRecipients_Notifications_NotificationId", "Fe02NotificationRecipients", "NotificationId", "Notifications", "Id", DeleteBehavior.Restrict),
        // FE-02 AMENDMENT-v0.5 §6 (UC-088): append-only contract amendment log.
        ("FK_ContractAmendments_OutputContracts_OutputContractId", "ContractAmendments", "OutputContractId", "OutputContracts", "Id", DeleteBehavior.Restrict),
        ("FK_ContractAmendments_Users_ActorId", "ContractAmendments", "ActorId", "Users", "Id", DeleteBehavior.Restrict),
        ("FK_ContractAmendments_Attachments_AppendixAttachmentId", "ContractAmendments", "AppendixAttachmentId", "Attachments", "Id", DeleteBehavior.Restrict),
        // FE-02 AMENDMENT-v0.9 §9 (GBR-156): append-only log of removed contract documents.
        ("FK_ContractDocumentRemovals_OutputContracts_OutputContractId", "ContractDocumentRemovals", "OutputContractId", "OutputContracts", "Id", DeleteBehavior.Restrict),
        ("FK_ContractDocumentRemovals_Users_RemovedBy", "ContractDocumentRemovals", "RemovedBy", "Users", "Id", DeleteBehavior.Restrict),
        ("FK_ContractDocumentRemovals_Attachments_AttachmentId", "ContractDocumentRemovals", "AttachmentId", "Attachments", "Id", DeleteBehavior.Restrict),
        ("FK_ContractDocumentRemovals_Attachments_ReplacementAttachmentId", "ContractDocumentRemovals", "ReplacementAttachmentId", "Attachments", "Id", DeleteBehavior.Restrict),
        // FE-02 AMENDMENT-v0.8 B4 (UC-094): commitment adjustment requests.
        ("FK_CommitmentAdjustmentRequests_OutputCommitments_OutputCommitmentId", "CommitmentAdjustmentRequests", "OutputCommitmentId", "OutputCommitments", "Id",
            DeleteBehavior.Restrict),
        // FE-02 AMENDMENT-v0.9: shipments, buyer returns, delivery tranches and member settlement; only rows owned by a parent cascade.
        ("FK_BuyerShipments_OutputContracts_OutputContractId", "BuyerShipments", "OutputContractId", "OutputContracts", "Id", DeleteBehavior.Restrict),
        ("FK_BuyerShipmentLines_BuyerShipments_BuyerShipmentId", "BuyerShipmentLines", "BuyerShipmentId", "BuyerShipments", "Id", DeleteBehavior.Cascade),
        ("FK_BuyerShipmentLines_DeliveryLots_DeliveryLotId", "BuyerShipmentLines", "DeliveryLotId", "DeliveryLots", "Id", DeleteBehavior.Restrict),
        ("FK_BuyerReturns_BuyerShipments_BuyerShipmentId", "BuyerReturns", "BuyerShipmentId", "BuyerShipments", "Id", DeleteBehavior.Restrict),
        ("FK_BuyerReturnLines_BuyerReturns_BuyerReturnId", "BuyerReturnLines", "BuyerReturnId", "BuyerReturns", "Id", DeleteBehavior.Cascade),
        ("FK_BuyerReturnLines_BuyerShipmentLines_BuyerShipmentLineId", "BuyerReturnLines", "BuyerShipmentLineId", "BuyerShipmentLines", "Id", DeleteBehavior.Restrict),
        ("FK_BuyerReturnLines_SettlementStatements_SettlementStatementId", "BuyerReturnLines", "SettlementStatementId", "SettlementStatements", "Id", DeleteBehavior.Restrict),
        ("FK_ContractDeliveryTranches_ContractItems_ContractItemId", "ContractDeliveryTranches", "ContractItemId", "ContractItems", "Id", DeleteBehavior.Cascade),
        ("FK_SettlementStatements_OutputContracts_OutputContractId", "SettlementStatements", "OutputContractId", "OutputContracts", "Id", DeleteBehavior.Restrict),
        ("FK_SettlementStatements_MemberOrchards_MemberOrchardId", "SettlementStatements", "MemberOrchardId", "MemberOrchards", "Id", DeleteBehavior.Restrict),
        ("FK_SettlementLines_SettlementStatements_SettlementStatementId", "SettlementLines", "SettlementStatementId", "SettlementStatements", "Id", DeleteBehavior.Cascade),
        ("FK_SettlementLines_DeliveryLots_DeliveryLotId", "SettlementLines", "DeliveryLotId", "DeliveryLots", "Id", DeleteBehavior.Restrict),
        ("FK_SettlementDeductions_SettlementStatements_SettlementStatementId", "SettlementDeductions", "SettlementStatementId", "SettlementStatements", "Id", DeleteBehavior.Cascade),
        ("FK_SettlementDeductions_InputHandoverLines_InputHandoverLineId", "SettlementDeductions", "InputHandoverLineId", "InputHandoverLines", "Id", DeleteBehavior.Restrict)
    ];

    public static (string Name, string Child, string Column, string Parent, string Key, DeleteBehavior Action) Describe(IForeignKey foreignKey)
        => (foreignKey.GetConstraintName()!, foreignKey.DeclaringEntityType.GetTableName()!,
            string.Join(",", foreignKey.Properties.Select(x => x.Name)), foreignKey.PrincipalEntityType.GetTableName()!,
            string.Join(",", foreignKey.PrincipalKey.Properties.Select(x => x.Name)), foreignKey.DeleteBehavior);

    public static bool IsReviewedDefinition((string Name, string Child, string Column, string Parent, string Key, DeleteBehavior Action) definition)
        => Expected.Contains(definition);

    public static bool IsFe02Relationship(IForeignKey foreignKey) => IsReviewedDefinition(Describe(foreignKey));
}
