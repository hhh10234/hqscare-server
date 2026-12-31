using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Contracts;

public sealed record ActiveProtocolSeason(Guid SeasonId, string SeasonName, int Version);

public sealed record ProtocolAdoptionSummaryResponse
{
    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public ProtocolAdoptionStatus AdoptionStatus { get; init; }
    public ProtocolAcknowledgmentSource? AcknowledgmentSource { get; init; }
    public DateTimeOffset AssignedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public Guid? FirstAppliedCropSeasonId { get; init; }
    public IReadOnlyList<ActiveProtocolSeason> ActiveSeasons { get; init; } = [];
}

public sealed record ProtocolAdoptionResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyLifecycleId { get; init; }
    public Guid MemberOrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public ProtocolAdoptionStatus AdoptionStatus { get; init; }
    public ProtocolAcknowledgmentSource? AcknowledgmentSource { get; init; }
    public DateTimeOffset AssignedAt { get; init; }
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public Guid? FirstAppliedCropSeasonId { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ProtocolAdoptionResponse()
    {
    }

    public ProtocolAdoptionResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
