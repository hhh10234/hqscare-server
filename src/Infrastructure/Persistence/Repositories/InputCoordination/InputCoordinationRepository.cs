using HQSCare.Domain.Entities;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputCoordinationRepository(ApplicationDbContext context) : IInputCoordinationRepository
{
    public Task<int> GetAuditRevisionAsync(string entityType, Guid id, CancellationToken ct) =>
        context.ChangeHistories.CountAsync(h => h.EntityType == entityType && h.EntityId == id, ct);

    public Task<InputCampaign?> GetCampaignAsync(Guid id, CancellationToken ct) => context.InputCampaigns
        .AsSplitQuery()
        .Include(c => c.CampaignItems).ThenInclude(i => i.Unit).Include(c => c.InputDemands)
        .Include(c => c.SupplierDeliveries).ThenInclude(d => d.SupplierDeliveryLines)
        .Include(c => c.InputHandovers).ThenInclude(h => h.InputHandoverLines)
        .FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<InputProduct>> GetProductsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        await context.InputProducts.Where(x => ids.Contains(x.Id)).ToListAsync(ct);
    public async Task<IReadOnlyList<Unit>> GetUnitsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        await context.Units.Where(x => ids.Contains(x.Id)).ToListAsync(ct);
    public async Task<IReadOnlyList<InventoryItem>> GetInventoryItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        await context.InventoryItems.Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id).ToListAsync(ct);
    public Task<InputHandover?> GetHandoverAsync(Guid id, CancellationToken ct) => context.InputHandovers
        .Include(x => x.InputHandoverLines).FirstOrDefaultAsync(x => x.Id == id, ct);
    public async Task AddCampaignAsync(InputCampaign campaign, CancellationToken ct) => await context.InputCampaigns.AddAsync(campaign, ct);
    public void TrackDraftItems(InputCampaign campaign) =>
        context.CampaignItems.AddRange(campaign.CampaignItems.Where(item => context.Entry(item).State == EntityState.Detached));
    public void RemoveDraft(InputCampaign campaign) => context.InputCampaigns.Remove(campaign);
    public async Task AddDemandAsync(InputDemand demand, CancellationToken ct) => await context.InputDemands.AddAsync(demand, ct);
    public async Task AddDeliveryAsync(SupplierDelivery delivery, CancellationToken ct) => await context.SupplierDeliveries.AddAsync(delivery, ct);
    public async Task AddHandoverAsync(InputHandover handover, CancellationToken ct) => await context.InputHandovers.AddAsync(handover, ct);

    public async Task AddPublicationNotificationsAsync(InputCampaign campaign, DateTimeOffset now, CancellationToken ct)
    {
        const int batchSize = 100;
        var recipients = context.Users.AsNoTracking().Where(u => u.IsActive && u.Role == Roles.OrchardOwner &&
            context.MemberOrchards.Any(o => o.OwnerId == u.Id && o.Status == OrchardStatus.Active));
        for (var offset = 0; ; offset += batchSize)
        {
            var ids = await recipients.OrderBy(u => u.Id).Skip(offset).Take(batchSize).Select(u => u.Id).ToListAsync(ct);
            context.Notifications.AddRange(ids.Select(id => Notification.Create(id, "InputCampaignPublished",
                $"Input campaign '{campaign.CampaignName}' has been published. Review the registration dates before submitting demand.", now, nameof(InputCampaign), campaign.Id)));
            if (ids.Count < batchSize)
            {
                break;
            }
        }
    }
}
