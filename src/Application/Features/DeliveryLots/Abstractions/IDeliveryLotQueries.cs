using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots;

public interface IDeliveryLotQueries
{
    Task<HQSCare.Application.Common.Models.PaginatedList<DeliveryLotDetailResponse>> GetPagedAsync(Guid actorId, bool representative,
        HQSCare.Domain.Enums.DeliveryLotStatus? status, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct);
    Task<DeliveryLotDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
}
