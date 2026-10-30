using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class FindingObservation : BaseEntity
{
    private FindingObservation()
    {
    }

    private FindingObservation(
        Guid id,
        Guid findingId,
        DateOnly observationDate,
        string observation)
        : base(id)
    {
        FindingId = findingId;
        ObservationDate = observationDate;
        Observation = observation.Trim();
    }

    public const int MaxObservationLength = 1000;

    public Guid FindingId { get; private set; }

    public DateOnly ObservationDate { get; private set; }

    public string Observation { get; private set; } = string.Empty;

    public Finding? Finding { get; private set; }

    internal static Result<FindingObservation> Create(
        Guid findingId,
        DateOnly observationDate,
        string observation)
    {
        if (string.IsNullOrWhiteSpace(observation))
        {
            return Result.Failure<FindingObservation>(FindingErrors.ObservationRequired);
        }

        var trimmed = observation.Trim();
        if (trimmed.Length > MaxObservationLength)
        {
            trimmed = trimmed[..MaxObservationLength];
        }

        return Result.Success(new FindingObservation(
            Guid.NewGuid(),
            findingId,
            observationDate,
            trimmed));
    }
}
