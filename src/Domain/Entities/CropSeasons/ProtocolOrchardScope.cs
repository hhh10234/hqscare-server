using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class ProtocolOrchardScope : BaseEntity
{
    private ProtocolOrchardScope()
    {
    }

    public Guid VarietyLifecycleId { get; private set; }

    public Guid VarietyId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidTo { get; private set; }

    public ProtocolOrchardScopeState State { get; private set; }

    public Guid? ReplacesScopeId { get; private set; }

    public string? Reason { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static ProtocolOrchardScope Create(
        VarietyLifecycle lifecycle, Guid orchardId, DateOnly from, DateOnly? to,
        ProtocolOrchardScopeState state, string? reason, Guid? replacesScopeId)
    {
        ArgumentNullException.ThrowIfNull(lifecycle);
        ArgumentOutOfRangeException.ThrowIfEqual(orchardId, Guid.Empty);
        if (to.HasValue && to.Value < from)
        {
            throw new ArgumentOutOfRangeException(nameof(to), "Scope end must be on or after its start.");
        }

        return new ProtocolOrchardScope
        {
            Id = Guid.NewGuid(),
            VarietyLifecycleId = lifecycle.Id,
            VarietyId = lifecycle.VarietyId,
            MemberOrchardId = orchardId,
            ValidFrom = from,
            ValidTo = to,
            State = state,
            Reason = reason,
            ReplacesScopeId = replacesScopeId
        };
    }

    public void EndBefore(DateOnly nextStart)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(nextStart, ValidFrom);
        ValidTo = nextStart.AddDays(-1);
    }
}
