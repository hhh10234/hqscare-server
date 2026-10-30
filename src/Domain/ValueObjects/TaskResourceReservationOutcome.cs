using HQSCare.Domain.Entities;

namespace HQSCare.Domain.ValueObjects;

public sealed record TaskResourceReservationOutcome
{
    internal TaskResourceReservationOutcome(TaskResource resource, TaskResourceShortageWarning? shortageWarning)
    {
        Resource = resource;
        ShortageWarning = shortageWarning;
    }

    public TaskResource Resource { get; }

    public TaskResourceShortageWarning? ShortageWarning { get; }
}
