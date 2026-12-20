namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed record WorkerInvitationActionRequest(string? RowVersion);

public sealed record ApproveWorkerRejoinRequest(
    string? RequestRowVersion,
    string? TaskRowVersion,
    Guid SelectedWorkerId);

public sealed record DenyWorkerRejoinRequest(
    string? RequestRowVersion,
    string? TaskRowVersion);

public sealed record ReserveWorkerRejoinAdmissionRequest(
    string? AdmissionReceiptId,
    string? TaskRowVersion);

public sealed record BootstrapWorkerPortalRequest(string? InvitationToken);

public sealed record JoinWorkerTaskRequest(string? Name, string? PhoneNumber);

public sealed record CreateWorkerProgressUpdateRequest(
    string? Note,
    string? IssueFlag,
    string? RowVersion);

public sealed record CompleteWorkerTaskRequest(
    IReadOnlyList<Guid>? PhotoAttachmentIds,
    string? CompletionNotes,
    string? RowVersion);
