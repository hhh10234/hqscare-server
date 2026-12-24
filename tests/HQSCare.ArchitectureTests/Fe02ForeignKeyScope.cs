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
        // FE-02 AMENDMENT-v0.8 B4 (UC-094): commitment adjustment requests.
        ("FK_CommitmentAdjustmentRequests_OutputCommitments_OutputCommitmentId", "CommitmentAdjustmentRequests", "OutputCommitmentId", "OutputCommitments", "Id",
            DeleteBehavior.Restrict)
    ];

    public static (string Name, string Child, string Column, string Parent, string Key, DeleteBehavior Action) Describe(IForeignKey foreignKey)
        => (foreignKey.GetConstraintName()!, foreignKey.DeclaringEntityType.GetTableName()!,
            string.Join(",", foreignKey.Properties.Select(x => x.Name)), foreignKey.PrincipalEntityType.GetTableName()!,
            string.Join(",", foreignKey.PrincipalKey.Properties.Select(x => x.Name)), foreignKey.DeleteBehavior);

    public static bool IsReviewedDefinition((string Name, string Child, string Column, string Parent, string Key, DeleteBehavior Action) definition)
        => Expected.Contains(definition);

    public static bool IsFe02Relationship(IForeignKey foreignKey) => IsReviewedDefinition(Describe(foreignKey));
}
