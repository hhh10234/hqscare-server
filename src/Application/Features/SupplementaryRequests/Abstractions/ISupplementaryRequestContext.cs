using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.SupplementaryRequests;

public sealed record SupplementaryReservationData(decimal AdditionalQuantity, decimal DeliveredQuantity,
    decimal PendingInspectionQuantity, DateOnly DeliveryDeadline, Guid? Id = null, bool IsOpen = true);
public sealed record SupplementaryItemContext(ContractItem Item, OutputContract Contract, decimal AcceptedQuantity,
    IReadOnlyList<SupplementaryReservationData> Reservations, IReadOnlyDictionary<Guid, Guid> Owners,
    IReadOnlySet<Guid>? UnavailableOrchards = null);

public interface ISupplementaryRequestContext
{
    Task<SupplementaryItemContext?> LoadAsync(Guid contractId, Guid itemId, IReadOnlyList<Guid> orchardIds, CancellationToken ct);
}
