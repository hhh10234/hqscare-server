using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed class WorkerInvitationResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public WorkerInvitationResponse(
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

    public WorkerInvitationResponse(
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
    WorkerInvitationResponse Invitation,
    bool IsNewlyCreated);

public sealed class RevokeWorkerInvitationResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public RevokeWorkerInvitationResponse(Guid taskId, bool invitationActive, string rowVersion)
    {
        TaskId = taskId;
        InvitationActive = invitationActive;
        _rowVersion = rowVersion;
    }

    public RevokeWorkerInvitationResponse(Guid taskId, bool invitationActive, Func<string> rowVersionProvider)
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
