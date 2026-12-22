using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Settlements;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// AMENDMENT-v0.9 §5 (UC-097 to UC-099).
internal sealed class SettlementContext(ApplicationDbContext db) : ISettlementContext
{
    private const string EntityType = "SettlementStatement";

    public async Task<SettlementContractFacts?> GetFactsAsync(Guid contractId, CancellationToken ct)
    {
        var contract = await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId).Select(c => new { c.ContractCode, c.Status,
            Delivered = c.ContractItems.Any(i => i.QuantityDeliveredToBuyer > 0m),
            Shipped = db.BuyerShipments.Any(s => s.OutputContractId == c.Id) }).SingleOrDefaultAsync(ct);
        if (contract is null)
        {
            return null;
        }
        var scope = db.DeliveryLots.AsNoTracking().Where(l => l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId);
        var pending = await scope.AnyAsync(l => l.Status == DeliveryLotStatus.Delivered || l.Status == DeliveryLotStatus.Received, ct);
        var lots = await scope.Where(l => l.Status == DeliveryLotStatus.Inspected).Select(l => new
        {
            l.Id, l.LotCode, l.MemberOrchardId, l.DeliveryDate, l.SupplyRequestItem!.ContractItemId, l.AcceptedQuantity, l.DowngradedQuantity,
            Fruit = l.SupplyRequestItem.ContractItem!.FruitType!.Name, Variety = l.SupplyRequestItem.ContractItem.Variety!.Name,
            l.SupplyRequestItem.ContractItem.Grade, l.SupplyRequestItem.MemberPurchasePrice, l.SupplyRequestItem.DowngradedMemberPrice,
            l.SupplyRequestItem.ServiceFeePerUnit,
            // D2: the terms the orchard agreed to; an allocation without a commitment falls back to the published terms.
            Agreed = db.OutputCommitments.Where(c => c.DeletedAt == null && c.MemberOrchardId == l.MemberOrchardId && c.SupplyRequestItemId == l.SupplyRequestItemId)
                .Select(c => new { c.AcceptedMemberPurchasePrice, c.AcceptedServiceFeePerUnit }).FirstOrDefault(),
            Shipped = db.BuyerShipmentLines.Where(s => s.DeliveryLotId == l.Id).Sum(s => (decimal?)s.Quantity) ?? 0m,
            Returned = db.BuyerReturnLines.Where(r => r.BuyerShipmentLine!.DeliveryLotId == l.Id).Sum(r => (decimal?)r.Quantity) ?? 0m,
            Unsettled = db.BuyerReturnLines.Where(r => r.BuyerShipmentLine!.DeliveryLotId == l.Id && r.SettlementStatementId == null)
                .Sum(r => (decimal?)r.Quantity) ?? 0m
        }).ToListAsync(ct);
        var quotas = await OrchardQuotas.LoadAsync(db, contractId, ct);
        var orchardIds = lots.Select(l => l.MemberOrchardId).Distinct().ToArray();
        // GBR-150: confirmed handovers of any campaign that no active statement deducts yet.
        var advances = await db.Set<InputHandoverLine>().AsNoTracking()
            .Where(h => orchardIds.Contains(h.InputHandover!.MemberOrchardId) && h.InputHandover.Status == HandoverStatus.Confirmed &&
                h.ReceivedQuantity > 0m && h.CampaignItem!.UnitPrice != null &&
                !db.SettlementDeductions.Any(d => d.ClaimedInputHandoverLineId == h.Id))
            .OrderBy(h => h.InputHandover!.HandoverDate).ThenBy(h => h.Id)
            .Select(h => new { h.InputHandover!.MemberOrchardId, h.Id, Product = h.CampaignItem!.InputProduct!.ProductName,
                h.CampaignItem.InputCampaign!.CampaignName, Quantity = h.ReceivedQuantity!.Value, Price = h.CampaignItem.UnitPrice!.Value }).ToListAsync(ct);
        return new SettlementContractFacts(contract.ContractCode, contract.Status, pending, contract.Delivered && !contract.Shipped,
            orchardIds.OrderBy(id => id).Select(orchard => new SettlementOrchardFacts(orchard,
                lots.Where(l => l.MemberOrchardId == orchard).Select(l => new SettlementLot(l.Id, l.LotCode, l.DeliveryDate, l.ContractItemId,
                    ItemName(l.Fruit, l.Variety, l.Grade), l.AcceptedQuantity ?? 0m, l.DowngradedQuantity ?? 0m, l.Shipped, l.Returned, l.Unsettled,
                    l.Agreed?.AcceptedMemberPurchasePrice ?? l.MemberPurchasePrice, l.DowngradedMemberPrice,
                    l.Agreed?.AcceptedServiceFeePerUnit ?? l.ServiceFeePerUnit)).ToArray(),
                quotas.Where(q => q.Key.OrchardId == orchard).ToDictionary(q => q.Key.ContractItemId, q => q.Value.Total),
                advances.Where(a => a.MemberOrchardId == orchard)
                    .Select(a => new InputAdvanceInput(a.Id, $"{a.Product} - {a.CampaignName}", a.Quantity, a.Price)).ToArray())).ToArray());
    }

    public async Task<IReadOnlyList<SettlementStatement>> GetStatementsAsync(Guid contractId, CancellationToken ct) =>
        await db.SettlementStatements.AsSplitQuery().Include(s => s.Lines).Include(s => s.Deductions)
            .Where(s => s.OutputContractId == contractId).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).ToListAsync(ct);

    public Task<SettlementStatement?> GetOwnAsync(Guid orchardId, Guid statementId, Guid ownerId, CancellationToken ct) =>
        db.SettlementStatements.SingleOrDefaultAsync(s => s.Id == statementId && s.MemberOrchardId == orchardId && s.MemberOrchard!.OwnerId == ownerId, ct);

    public async Task AddAsync(SettlementStatement statement, CancellationToken ct) => await db.SettlementStatements.AddAsync(statement, ct);

    public void Remove(SettlementStatement draft) => db.SettlementStatements.Remove(draft);

    public async Task<IReadOnlyList<BuyerReturnLine>> GetReturnLinesAsync(Guid contractId, Guid orchardId, Guid? statementId, CancellationToken ct) =>
        await db.BuyerReturnLines.Where(r => r.SettlementStatementId == statementId && r.BuyerReturn!.BuyerShipment!.OutputContractId == contractId &&
            r.BuyerShipmentLine!.DeliveryLot!.MemberOrchardId == orchardId).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, CropSeason>> GetSeasonsByLotAsync(IReadOnlyList<Guid> lotIds, CancellationToken ct) =>
        await db.DeliveryLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).Select(l => new { l.Id, Season = l.CropSeason! })
            .ToDictionaryAsync(x => x.Id, x => x.Season, ct);

    public Task AddRevenueAsync(IReadOnlyList<RevenueTransaction> transactions, CancellationToken ct) => db.RevenueTransactions.AddRangeAsync(transactions, ct);

    public async Task<IReadOnlyDictionary<Guid, Guid?>> GetOwnersAsync(IReadOnlyList<Guid> orchardIds, CancellationToken ct) =>
        await db.MemberOrchards.AsNoTracking().Where(o => orchardIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OwnerId, ct);

    public Task<string> GetOrchardNameAsync(Guid orchardId, CancellationToken ct) =>
        db.MemberOrchards.AsNoTracking().Where(o => o.Id == orchardId).Select(o => o.OrchardName).SingleAsync(ct);

    public async Task<IReadOnlyList<SettlementStatementResponse>?> ListForContractAsync(Guid contractId, CancellationToken ct)
    {
        if (!await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct))
        {
            return null;
        }
        var statements = await Read(db.SettlementStatements.Where(s => s.OutputContractId == contractId)).OrderBy(s => s.MemberOrchard!.OrchardName)
            .ThenBy(s => s.CreatedAt).ToListAsync(ct);
        var ids = statements.Select(s => s.Id).ToArray();
        var receipts = await db.Set<Attachment>().AsNoTracking().Where(a => a.EntityType == EntityType && ids.Contains(a.EntityId))
            .Select(a => new { a.EntityId, a.Id, a.FileName }).ToDictionaryAsync(a => a.EntityId, ct);
        var unsettled = (await db.BuyerReturnLines.AsNoTracking()
            .Where(r => r.SettlementStatementId == null && r.BuyerReturn!.BuyerShipment!.OutputContractId == contractId)
            .Select(r => r.BuyerShipmentLine!.DeliveryLot!.MemberOrchardId).Distinct().ToListAsync(ct)).ToHashSet();
        return statements.Select(s => new SettlementStatementResponse(s.Id, s.MemberOrchardId, s.MemberOrchard!.OrchardName, s.Kind, s.Status,
            s.StatementNumber, s.SaleAmount, s.DeductionAmount, s.PayableAmount, s.OutstandingBalance, s.IssuedAt, s.RespondedAt, s.DisputeReason,
            s.CancelledAt, s.CancellationReason, s.PaymentDate, s.PaymentMethod, s.PaymentReference,
            receipts.GetValueOrDefault(s.Id)?.Id, receipts.GetValueOrDefault(s.Id)?.FileName, s.IsActive && unsettled.Contains(s.MemberOrchardId),
            s.Lines.Select(ToLine).ToArray(), s.Deductions.Select(ToDeduction).ToArray(), s.RowVersion)).ToArray();
    }

    public async Task<PaginatedList<OrchardSettlementStatementResponse>?> ListForOrchardAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize,
        CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct))
        {
            return null;
        }
        var scope = db.SettlementStatements.Where(s => s.MemberOrchardId == orchardId && s.Status != SettlementStatementStatus.Draft);
        var count = await scope.CountAsync(ct);
        var statements = await Read(scope).OrderByDescending(s => s.IssuedAt).ThenBy(s => s.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);
        var contracts = statements.Select(s => s.OutputContractId).Distinct().ToArray();
        var requests = await db.OrchardSupplyRequests.AsNoTracking().Where(r => contracts.Contains(r.OutputContractId) && r.PublishedDate != null)
            .Select(r => new { r.OutputContractId, r.RequestCode }).ToListAsync(ct);
        return new PaginatedList<OrchardSettlementStatementResponse>(statements.Select(s => new OrchardSettlementStatementResponse(s.Id, s.Kind, s.Status,
            s.StatementNumber!, requests.Where(r => r.OutputContractId == s.OutputContractId).Select(r => r.RequestCode).Order().ToArray(), s.SaleAmount,
            s.DeductionAmount, s.PayableAmount, s.OutstandingBalance, s.IssuedAt!.Value, s.RespondedAt, s.DisputeReason, s.PaymentDate, s.PaymentMethod,
            s.PaymentReference, s.Lines.Select(ToLine).ToArray(), s.Deductions.Where(d => !d.IsExcluded).Select(ToDeduction).ToArray(), s.RowVersion))
            .ToList(), count, pageNumber, pageSize);
    }

    private static IQueryable<SettlementStatement> Read(IQueryable<SettlementStatement> source) => source.AsNoTracking().AsSplitQuery()
        .Include(s => s.MemberOrchard).Include(s => s.Deductions)
        .Include(s => s.Lines).ThenInclude(l => l.DeliveryLot).ThenInclude(l => l!.SupplyRequestItem).ThenInclude(i => i!.ContractItem).ThenInclude(i => i!.FruitType)
        .Include(s => s.Lines).ThenInclude(l => l.DeliveryLot).ThenInclude(l => l!.SupplyRequestItem).ThenInclude(i => i!.ContractItem).ThenInclude(i => i!.Variety)
        .Include(s => s.Lines).ThenInclude(l => l.DeliveryLot).ThenInclude(l => l!.SupplyRequestItem).ThenInclude(i => i!.ContractItem).ThenInclude(i => i!.Unit);

    private static SettlementLineResponse ToLine(SettlementLine line)
    {
        var item = line.DeliveryLot!.SupplyRequestItem!.ContractItem!;
        return new SettlementLineResponse(line.Id, line.Kind, line.DeliveryLotId, line.DeliveryLot.LotCode, ItemName(item.FruitType!.Name, item.Variety?.Name, null),
            line.Kind == SettlementLineKind.Substandard ? null : line.DeliveryLot.Grade ?? item.Grade, item.Unit!.Code, line.Quantity, line.UnitPrice, line.Amount);
    }

    private static SettlementDeductionResponse ToDeduction(SettlementDeduction deduction) => new(deduction.Id, deduction.Kind, deduction.Description,
        deduction.Quantity, deduction.UnitPrice, deduction.Amount, deduction.InputHandoverLineId, deduction.IsExcluded);

    private static string ItemName(string fruit, string? variety, string? grade) =>
        string.Join(" - ", new[] { fruit, variety, grade }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
