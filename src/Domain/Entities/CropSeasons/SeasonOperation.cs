using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

/// <summary>Append-only decision. Corrections refer back to the original request.</summary>
public sealed class SeasonOperation : BaseEntity
{
    private SeasonOperation() { }

    public long Sequence { get; private set; }
    public Guid CropSeasonId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid RecordedBy { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public string Snapshot { get; private set; } = string.Empty;

    public static SeasonOperation Record(Guid season, Guid request, Guid actor, DateTimeOffset at,
        string kind, string payload, string snapshot)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(season, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(request, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(actor, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        return new SeasonOperation
        {
            Id = Guid.NewGuid(), CropSeasonId = season, RequestId = request, RecordedBy = actor,
            RecordedAt = at.ToUniversalTime(), Kind = kind, Payload = payload, Snapshot = snapshot
        };
    }
}
