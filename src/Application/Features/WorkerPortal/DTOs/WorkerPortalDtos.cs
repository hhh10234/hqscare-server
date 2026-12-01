using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.WorkerPortal.DTOs;

public sealed record WorkerInvitationActionRequest(string? RowVersion);

public sealed class WorkerInvitationResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public WorkerInvitationResponseDto(
        Guid taskId,
        string invitationUrl,
        int generation,
        bool invitationActive,
        string rowVersion)
    {
        TaskId = taskId;
        InvitationUrl = invitationUrl;
        Generation = generation;
        InvitationActive = invitationActive;
        _rowVersion = rowVersion;
    }

    public WorkerInvitationResponseDto(
        Guid taskId,
        string invitationUrl,
        int generation,
        bool invitationActive,
        Func<string> rowVersionProvider)
    {
        TaskId = taskId;
        InvitationUrl = invitationUrl;
        Generation = generation;
        InvitationActive = invitationActive;
        _rowVersionProvider = rowVersionProvider;
    }

    public Guid TaskId { get; init; }
    public string InvitationUrl { get; init; } = string.Empty;
    public int Generation { get; init; }
    public bool InvitationActive { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
}

public sealed record CreateWorkerInvitationResult(
    WorkerInvitationResponseDto Invitation,
    bool IsNewlyCreated);

public sealed class RevokeWorkerInvitationResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public RevokeWorkerInvitationResponseDto(Guid taskId, bool invitationActive, string rowVersion)
    {
        TaskId = taskId;
        InvitationActive = invitationActive;
        _rowVersion = rowVersion;
    }

    public RevokeWorkerInvitationResponseDto(Guid taskId, bool invitationActive, Func<string> rowVersionProvider)
    {
        TaskId = taskId;
        InvitationActive = invitationActive;
        _rowVersionProvider = rowVersionProvider;
    }

    public Guid TaskId { get; init; }
    public bool InvitationActive { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
}

public sealed record ApproveWorkerRejoinRequestDto(
    string? RequestRowVersion,
    string? TaskRowVersion,
    Guid SelectedWorkerId);

public sealed record DenyWorkerRejoinRequestDto(
    string? RequestRowVersion,
    string? TaskRowVersion);

public sealed record WorkerRejoinRequestItemDto(
    Guid RequestId,
    string RequestedName,
    string RequestedPhone,
    string Status,
    string SeatClass,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string RequestRowVersion,
    string TaskRowVersion);

public sealed class WorkerRejoinDecisionResponseDto
{
    private readonly Func<string>? _requestRowVersionProvider;
    private readonly Func<string>? _taskRowVersionProvider;
    private string _requestRowVersion = string.Empty;
    private string _taskRowVersion = string.Empty;

    [JsonConstructor]
    public WorkerRejoinDecisionResponseDto(
        Guid requestId,
        string status,
        string requestRowVersion,
        string taskRowVersion)
    {
        RequestId = requestId;
        Status = status;
        _requestRowVersion = requestRowVersion;
        _taskRowVersion = taskRowVersion;
    }

    public WorkerRejoinDecisionResponseDto(
        Guid requestId,
        string status,
        Func<string> requestRowVersionProvider,
        Func<string> taskRowVersionProvider)
    {
        RequestId = requestId;
        Status = status;
        _requestRowVersionProvider = requestRowVersionProvider;
        _taskRowVersionProvider = taskRowVersionProvider;
    }

    public Guid RequestId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string RequestRowVersion
    {
        get => _requestRowVersionProvider is null ? _requestRowVersion : _requestRowVersionProvider();
        init => _requestRowVersion = value;
    }
    public string TaskRowVersion
    {
        get => _taskRowVersionProvider is null ? _taskRowVersion : _taskRowVersionProvider();
        init => _taskRowVersion = value;
    }
}

public sealed record ReserveWorkerRejoinAdmissionRequestDto(
    string? AdmissionReceiptId,
    string? TaskRowVersion);

public sealed class WorkerRejoinAdmissionReservationDto
{
    private readonly Func<string>? _taskRowVersionProvider;
    private string _taskRowVersion = string.Empty;

    [JsonConstructor]
    public WorkerRejoinAdmissionReservationDto(
        Guid reservationId,
        Guid taskId,
        string admissionReceiptId,
        string status,
        DateTimeOffset expiresAt,
        string taskRowVersion)
    {
        ReservationId = reservationId;
        TaskId = taskId;
        AdmissionReceiptId = admissionReceiptId;
        Status = status;
        ExpiresAt = expiresAt;
        _taskRowVersion = taskRowVersion;
    }

    public WorkerRejoinAdmissionReservationDto(
        Guid reservationId,
        Guid taskId,
        string admissionReceiptId,
        string status,
        DateTimeOffset expiresAt,
        Func<string> taskRowVersionProvider)
    {
        ReservationId = reservationId;
        TaskId = taskId;
        AdmissionReceiptId = admissionReceiptId;
        Status = status;
        ExpiresAt = expiresAt;
        _taskRowVersionProvider = taskRowVersionProvider;
    }

    public Guid ReservationId { get; init; }
    public Guid TaskId { get; init; }
    public string AdmissionReceiptId { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; init; }
    public string TaskRowVersion
    {
        get => _taskRowVersionProvider is null ? _taskRowVersion : _taskRowVersionProvider();
        init => _taskRowVersion = value;
    }
}

public sealed record BootstrapWorkerPortalRequestDto(string? InvitationToken);

public sealed record JoinWorkerTaskRequestDto(string? Name, string? PhoneNumber);

public sealed record WorkerBootstrapResponseDto(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string AdmissionReceiptId);

public sealed record WorkerJoinSessionDto(
    Guid TaskId,
    Guid WorkerId,
    Guid ParticipantId,
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt);

public sealed record WorkerRecoveryReceiptDto(
    Guid RequestId,
    string Status,
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string PollUrl);

public sealed record WorkerRejoinStatusResponseDto(
    Guid RequestId,
    string Status,
    DateTimeOffset ExpiresAt);

public enum WorkerJoinOutcomeKind
{
    Created = 1,
    ReplayedSession = 2,
    RecoveryPending = 3
}

public sealed record JoinWorkerTaskResult(
    WorkerJoinOutcomeKind Kind,
    WorkerJoinSessionDto? Session,
    WorkerRecoveryReceiptDto? RecoveryReceipt);

public sealed record RedeemWorkerRecoveryResult(
    bool IsReplay,
    WorkerJoinSessionDto Session);
