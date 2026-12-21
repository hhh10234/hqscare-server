using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInputCoordinationRepository
{
    Task<int> GetAuditRevisionAsync(string entityType, Guid id, CancellationToken ct);
    Task<InputCampaign?> GetCampaignAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<InputProduct>> GetProductsAsync(IReadOnlyList<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<Unit>> GetUnitsAsync(IReadOnlyList<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<InventoryItem>> GetInventoryItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct);
    Task<InputHandover?> GetHandoverAsync(Guid id, CancellationToken ct);
    Task AddCampaignAsync(InputCampaign campaign, CancellationToken ct);
    void TrackDraftItems(InputCampaign campaign) => throw new NotSupportedException();
    void RemoveDraft(InputCampaign campaign) => throw new NotSupportedException();
    Task AddDemandAsync(InputDemand demand, CancellationToken ct);
    Task AddDeliveryAsync(SupplierDelivery delivery, CancellationToken ct);
    Task AddHandoverAsync(InputHandover handover, CancellationToken ct);
    Task AddPublicationNotificationsAsync(InputCampaign campaign, DateTimeOffset now, CancellationToken ct);
}
