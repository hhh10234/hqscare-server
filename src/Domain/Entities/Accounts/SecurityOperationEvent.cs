using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class SecurityOperationEvent : BaseEntity
{
    private SecurityOperationEvent()
    {
    }

    public Guid OperationId { get; private set; }

    public SecurityOperationStep Step { get; private set; }

    public SecurityOperationState State { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static SecurityOperationEvent Create(
        Guid operationId, SecurityOperationStep step, SecurityOperationState state, DateTimeOffset now)
    {
        if (operationId == Guid.Empty)
        {
            throw new ArgumentException("Operation identifier must not be empty.", nameof(operationId));
        }

        if (!Enum.IsDefined(step))
        {
            throw new ArgumentOutOfRangeException(nameof(step));
        }

        if (!Enum.IsDefined(state) || state == SecurityOperationState.NotRequired)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        return new SecurityOperationEvent
        {
            Id = Guid.NewGuid(),
            OperationId = operationId,
            Step = step,
            State = state,
            OccurredAt = now.ToUniversalTime()
        };
    }
}
