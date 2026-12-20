using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using HQSCare.Application.Features.InputCoordination.Common;

namespace HQSCare.Infrastructure.Persistence.Interceptors;

internal sealed class InputCoordinationAuditInterceptor(InputCoordinationOperationContext operation,
    ICurrentUser user, IClientIpProvider clientIp, TimeProvider clock) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken ct = default)
    {
        var context = eventData.Context;
        if (!operation.IsActive || context is null)
        {
            return base.SavingChangesAsync(eventData, result, ct);
        }

        var entries = context.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified &&
            e.Entity is InputCampaign or CampaignItem or InputDemand or SupplierDelivery or SupplierDeliveryLine or
                InputHandover or InputHandoverLine or InventoryItem or InventoryMovement or Notification).ToArray();
        foreach (var entry in entries)
        {
            var id = (Guid)entry.Property("Id").CurrentValue!;
            var fields = entry.Properties.Where(p => entry.State == EntityState.Added || p.IsModified).ToArray();
            var action = entry.State == EntityState.Added ? "Create" : "Update";
            if (entry.Entity is InputDemand { RequestedQuantity: 0m })
            {
                action = "Delete";
            }

            var before = entry.State == EntityState.Added ? null : JsonSerializer.Serialize(fields.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue));
            var after = JsonSerializer.Serialize(fields.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue));
            context.Set<ChangeHistory>().Add(ChangeHistory.Create(entry.Metadata.ClrType.Name, id, action,
                string.Join(",", fields.Select(p => p.Metadata.Name)), before, after, operation.Reason,
                user.Id, ActorType.User, clock.GetUtcNow(), clientIp.ClientIp));
        }
        if (operation.CampaignId.HasValue && !entries.Any(e => e.Entity is InputCampaign c && c.Id == operation.CampaignId.Value))
        {
            // Record an aggregate coordination event even when only child rows changed.
            // Its persisted audit count is the revision, without adding a schema column.
            context.Set<ChangeHistory>().Add(ChangeHistory.Create(nameof(InputCampaign), operation.CampaignId.Value,
                "Update", "Coordination", null, null, operation.Reason, user.Id, ActorType.User, clock.GetUtcNow(), clientIp.ClientIp));
        }
        return base.SavingChangesAsync(eventData, result, ct);
    }
}
