using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FulfillmentQueries(ApplicationDbContext context) : IFulfillmentQueries
{
    public async Task<PaginatedList<OrchardSupplyContributionResponse>?> GetOrchardContributionAsync(
        Guid orchardId, Guid actorId, Guid? itemId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        var owned = context.MemberOrchards.AsNoTracking().Where(x => x.Id == orchardId && x.OwnerId == actorId);
        if (!await owned.AnyAsync(ct))
        {
            return null;
        }

        var commitments = context.OutputCommitments.AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId && x.DeletedAt == null)
            .Select(x => x.SupplyRequestItem!.ContractItemId);
        var allocations = context.ContractAllocations.AsNoTracking().Where(x => x.MemberOrchardId == orchardId)
            .Select(x => x.SupplyRequestItem!.ContractItemId);
        var lots = context.DeliveryLots.AsNoTracking().Where(x => x.MemberOrchardId == orchardId)
            .Select(x => x.SupplyRequestItem!.ContractItemId);
        var supplementary = context.SupplementaryRequests.AsNoTracking().Where(x => x.MemberOrchardId == orchardId)
            .Select(x => x.ContractItemId);
        var itemIds = commitments.Union(allocations).Union(lots).Union(supplementary);
        var items = context.ContractItems.AsNoTracking()
            .Where(item => itemIds.Contains(item.Id) && (!itemId.HasValue || item.Id == itemId.Value) && owned.Any());
        var count = await items.CountAsync(ct);
        var page = await items.OrderBy(item => item.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(item => new OrchardSupplyContributionResponse(
                item.OutputContractId, item.Id, item.UnitId,
                item.SupplyRequestItems.SelectMany(x => x.OutputCommitments)
                    .Where(x => x.MemberOrchardId == orchardId && x.DeletedAt == null).Sum(x => (decimal?)x.CommittedQuantity) ?? 0m,
                item.SupplyRequestItems.SelectMany(x => x.ContractAllocations)
                    .Where(x => x.MemberOrchardId == orchardId).Sum(x => (decimal?)x.AllocatedQuantity) ?? 0m,
                item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && x.Status != DeliveryLotStatus.Cancelled).Sum(x => (decimal?)x.DeliveredQuantity) ?? 0m,
                item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && x.Status == DeliveryLotStatus.Inspected).Sum(x => x.AcceptedQuantity) ?? 0m,
                item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && x.Status == DeliveryLotStatus.Inspected).Sum(x => x.RejectedQuantity) ?? 0m,
                item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && (x.Status == DeliveryLotStatus.Delivered || x.Status == DeliveryLotStatus.Received))
                    .Sum(x => (decimal?)(x.Status == DeliveryLotStatus.Received ? x.ReceivedQuantity ?? x.DeliveredQuantity : x.DeliveredQuantity)) ?? 0m,
                // The deadline the orchard agreed to, not the contract's: the buyer may have allowed more time in an amendment (GBR-122).
                item.SupplyRequestItems.Where(x => x.OutputCommitments.Any(c => c.MemberOrchardId == orchardId && c.DeletedAt == null) ||
                        x.ContractAllocations.Any(a => a.MemberOrchardId == orchardId) || x.DeliveryLots.Any(l => l.MemberOrchardId == orchardId))
                    .Max(x => (DateOnly?)x.DeliveryDeadline) ??
                    context.SupplementaryRequests.Where(x => x.MemberOrchardId == orchardId && x.ContractItemId == item.Id).Max(x => (DateOnly?)x.DeliveryDeadline) ??
                    item.DeliveryDeadline)
            {
                TotalReceived = item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && x.Status != DeliveryLotStatus.Cancelled && x.ReceivedQuantity != null).Sum(x => x.ReceivedQuantity) ?? 0m,
                TotalShrinkage = item.SupplyRequestItems.SelectMany(x => x.DeliveryLots)
                    .Where(x => x.MemberOrchardId == orchardId && x.Status != DeliveryLotStatus.Cancelled && x.ReceivedQuantity != null).Sum(x => x.DeliveredQuantity - x.ReceivedQuantity) ?? 0m,
                TotalShipped = context.BuyerShipmentLines.Where(x => x.DeliveryLot!.MemberOrchardId == orchardId && x.DeliveryLot.SupplyRequestItem!.ContractItemId == item.Id)
                    .Sum(x => (decimal?)x.Quantity) ?? 0m,
                TotalReturned = context.BuyerReturnLines.Where(x => x.BuyerShipmentLine!.DeliveryLot!.MemberOrchardId == orchardId &&
                    x.BuyerShipmentLine.DeliveryLot.SupplyRequestItem!.ContractItemId == item.Id).Sum(x => (decimal?)x.Quantity) ?? 0m
            }).ToListAsync(ct);
        // Re-check scope after separate count/page reads; never return a former owner's page after reassignment.
        if (!await owned.AnyAsync(ct))
        {
            return null;
        }
        return new PaginatedList<OrchardSupplyContributionResponse>(page, count, pageNumber, pageSize);
    }

    public async Task<PaginatedList<ContractFulfillmentContributionResponse>?> GetContributionsAsync(
        Guid contractId, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        var exists = await context.OutputContracts.AsNoTracking()
            .AnyAsync(contract => contract.Id == contractId &&
                (!itemId.HasValue || contract.ContractItems.Any(item => item.Id == itemId.Value)), ct);
        if (!exists)
        {
            return null;
        }

        // Union participant identities before aggregation; joins cannot multiply independent quantities.
        var commitments = context.OutputCommitments.AsNoTracking()
            .Where(x => x.DeletedAt == null && x.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .Select(x => new { ContractItemId = x.SupplyRequestItem!.ContractItemId, x.MemberOrchardId });
        var allocations = context.ContractAllocations.AsNoTracking()
            .Where(x => x.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .Select(x => new { ContractItemId = x.SupplyRequestItem!.ContractItemId, x.MemberOrchardId });
        var lots = context.DeliveryLots.AsNoTracking()
            .Where(x => x.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .Select(x => new { ContractItemId = x.SupplyRequestItem!.ContractItemId, x.MemberOrchardId });
        var supplementary = context.SupplementaryRequests.AsNoTracking()
            .Where(x => x.ContractItem!.OutputContractId == contractId)
            .Select(x => new { x.ContractItemId, x.MemberOrchardId });
        var pairs = commitments.Union(allocations).Union(lots).Union(supplementary)
            .Where(x => (!itemId.HasValue || x.ContractItemId == itemId.Value) &&
                (!orchardId.HasValue || x.MemberOrchardId == orchardId.Value));
        var count = await pairs.CountAsync(ct);
        var page = await (
            from pair in pairs
            join item in context.ContractItems.AsNoTracking() on pair.ContractItemId equals item.Id
            join orchard in context.MemberOrchards.AsNoTracking() on pair.MemberOrchardId equals orchard.Id
            orderby pair.ContractItemId, pair.MemberOrchardId
            select new ContractFulfillmentContributionResponse(
                item.Id, orchard.Id, orchard.OrchardName, item.UnitId,
                context.OutputCommitments.Where(x => x.DeletedAt == null && x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .Sum(x => (decimal?)x.CommittedQuantity) ?? 0m,
                context.ContractAllocations.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .Sum(x => (decimal?)x.AllocatedQuantity) ?? 0m,
                context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id &&
                        x.Status != DeliveryLotStatus.Cancelled)
                    .Sum(x => (decimal?)x.DeliveredQuantity) ?? 0m,
                context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id && x.Status == DeliveryLotStatus.Inspected)
                    .Sum(x => x.AcceptedQuantity) ?? 0m,
                context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id && x.Status == DeliveryLotStatus.Inspected)
                    .Sum(x => x.RejectedQuantity) ?? 0m,
                context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id &&
                        (x.Status == DeliveryLotStatus.Delivered || x.Status == DeliveryLotStatus.Received))
                    .Sum(x => (decimal?)(x.Status == DeliveryLotStatus.Received ? x.ReceivedQuantity ?? x.DeliveredQuantity : x.DeliveredQuantity)) ?? 0m,
                item.DeliveryDeadline)
            {
                AcceptedAllocation = context.ContractAllocations.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .Sum(x => (decimal?)x.AcceptedQuantity) ?? 0m,
                AllocationResponseStatus = context.ContractAllocations.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .OrderByDescending(x => x.AllocationDate).Select(x => (OfferResponseStatus?)x.ResponseStatus).FirstOrDefault(),
                AllocationResponseDeadline = context.ContractAllocations.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .OrderByDescending(x => x.AllocationDate).Select(x => x.ResponseDeadline).FirstOrDefault(),
                AllocationDeclineReason = context.ContractAllocations.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id)
                    .OrderByDescending(x => x.AllocationDate).Select(x => x.DeclineReason).FirstOrDefault(),
                TotalReceived = context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id &&
                    x.Status != DeliveryLotStatus.Cancelled && x.ReceivedQuantity != null).Sum(x => x.ReceivedQuantity) ?? 0m,
                TotalShrinkage = context.DeliveryLots.Where(x => x.MemberOrchardId == orchard.Id && x.SupplyRequestItem!.ContractItemId == item.Id &&
                    x.Status != DeliveryLotStatus.Cancelled && x.ReceivedQuantity != null).Sum(x => x.DeliveredQuantity - x.ReceivedQuantity) ?? 0m,
                TotalShipped = context.BuyerShipmentLines.Where(x => x.DeliveryLot!.MemberOrchardId == orchard.Id && x.DeliveryLot.SupplyRequestItem!.ContractItemId == item.Id)
                    .Sum(x => (decimal?)x.Quantity) ?? 0m,
                TotalReturned = context.BuyerReturnLines.Where(x => x.BuyerShipmentLine!.DeliveryLot!.MemberOrchardId == orchard.Id &&
                    x.BuyerShipmentLine.DeliveryLot.SupplyRequestItem!.ContractItemId == item.Id).Sum(x => (decimal?)x.Quantity) ?? 0m
            })
            .Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PaginatedList<ContractFulfillmentContributionResponse>(page, count, pageNumber, pageSize);
    }

    public Task<FulfillmentSummaryResponse?> GetSummaryAsync(
        Guid contractId, Guid? itemId, DateOnly currentDateVietnam, CancellationToken ct = default)
        => context.OutputContracts.AsNoTracking()
            .Where(contract => contract.Id == contractId &&
                (!itemId.HasValue || contract.ContractItems.Any(item => item.Id == itemId.Value)))
            .Select(contract => new FulfillmentSummaryResponse(
                contract.Id, contract.Status, contract.RowVersion,
                contract.ContractItems.Where(item => !itemId.HasValue || item.Id == itemId.Value)
                    .OrderBy(item => item.Id)
                    .Select(item => new
                    {
                        item.Id,
                        item.UnitId,
                        item.RequiredQuantity,
                        item.DeliveryDeadline,
                        item.TolerancePercent,
                        Received = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status != DeliveryLotStatus.Cancelled).Sum(lot => lot.ReceivedQuantity) ?? 0m,
                        Shrinkage = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status != DeliveryLotStatus.Cancelled && lot.ReceivedQuantity != null)
                            .Sum(lot => lot.DeliveredQuantity - lot.ReceivedQuantity) ?? 0m,
                        Shipped = context.BuyerShipmentLines.Where(line => line.DeliveryLot!.SupplyRequestItem!.ContractItemId == item.Id)
                            .Sum(line => (decimal?)line.Quantity) ?? 0m,
                        Returned = context.BuyerReturnLines.Where(line => line.BuyerShipmentLine!.DeliveryLot!.SupplyRequestItem!.ContractItemId == item.Id)
                            .Sum(line => (decimal?)line.Quantity) ?? 0m,
                        Committed = item.SupplyRequestItems.SelectMany(request => request.OutputCommitments)
                            .Where(commitment => commitment.DeletedAt == null)
                            .Sum(commitment => (decimal?)commitment.CommittedQuantity) ?? 0m,
                        Allocated = item.SupplyRequestItems.SelectMany(request => request.ContractAllocations)
                            .Sum(allocation => (decimal?)allocation.AllocatedQuantity) ?? 0m,
                        Delivered = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status != DeliveryLotStatus.Cancelled)
                            .Sum(lot => (decimal?)lot.DeliveredQuantity) ?? 0m,
                        Accepted = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status == DeliveryLotStatus.Inspected)
                            .Sum(lot => lot.AcceptedQuantity) ?? 0m,
                        Rejected = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status == DeliveryLotStatus.Inspected)
                            .Sum(lot => lot.RejectedQuantity) ?? 0m,
                        Pending = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status == DeliveryLotStatus.Delivered || lot.Status == DeliveryLotStatus.Received)
                            .Sum(lot => (decimal?)(lot.Status == DeliveryLotStatus.Received ? lot.ReceivedQuantity ?? lot.DeliveredQuantity : lot.DeliveredQuantity)) ?? 0m
                    })
                    .Select(item => new FulfillmentItemSummaryResponse(
                        item.Id, item.UnitId, item.RequiredQuantity, item.Committed, item.Allocated,
                        item.Delivered, item.Accepted, item.Rejected, item.Pending,
                        item.RequiredQuantity > item.Accepted ? item.RequiredQuantity - item.Accepted : 0m,
                        item.DeliveryDeadline, currentDateVietnam > item.DeliveryDeadline && item.RequiredQuantity > item.Accepted)
                    {
                        TolerancePercent = item.TolerancePercent, TotalReceived = item.Received, TotalShrinkage = item.Shrinkage,
                        TotalShipped = item.Shipped, TotalReturned = item.Returned
                    })
                    .ToList()))
            .SingleOrDefaultAsync(ct);
}
