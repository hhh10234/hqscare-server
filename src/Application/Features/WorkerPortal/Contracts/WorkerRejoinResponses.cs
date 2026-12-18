using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed record WorkerRejoinRequestItemResponse(
    Guid RequestId,
    string RequestedName,
    string RequestedPhone,
    string Status,
    string SeatClass,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string RequestRowVersion,
    string TaskRowVersion);

public sealed class WorkerRejoinDecisionResponse
{
    private readonly Func<string>? _requestRowVersionProvider;
    private readonly Func<string>? _taskRowVersionProvider;
    private string _requestRowVersion = string.Empty;
    private string _taskRowVersion = string.Empty;

    [JsonConstructor]
    public WorkerRejoinDecisionResponse(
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

    public WorkerRejoinDecisionResponse(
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

public sealed class WorkerRejoinAdmissionReservationResponse
{
    private readonly Func<string>? _taskRowVersionProvider;
    private string _taskRowVersion = string.Empty;

    [JsonConstructor]
    public WorkerRejoinAdmissionReservationResponse(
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

    public WorkerRejoinAdmissionReservationResponse(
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

public sealed record WorkerRejoinStatusResponse(
    Guid RequestId,
    string Status,
    DateTimeOffset ExpiresAt);
