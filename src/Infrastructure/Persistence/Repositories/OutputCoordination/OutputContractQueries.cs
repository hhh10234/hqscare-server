using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.Common;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Mapping;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractQueries(ApplicationDbContext db) : IOutputContractQueries
{
    private const string AttachmentEntityType = "OutputContract";

    public async Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct)
    {
        var contract = await db.OutputContracts.AsNoTracking().AsSplitQuery().Include(c => c.ContractItems).ThenInclude(i => i.DeliveryTranches)
            .SingleOrDefaultAsync(c => c.Id == id, ct);
        if (contract is null)
        {
            return null;
        }
        var finalAttachments = await db.Set<Attachment>().AsNoTracking().Where(a => a.EntityType == AttachmentEntityType && a.EntityId == id
                && a.DocumentKind == DocumentKind.FinalDeliveryReceipt)
            .OrderBy(a => a.UploadedAt).ThenBy(a => a.Id).Select(a => a.Id).ToListAsync(ct);
        return new OutputContractDetailResponse
        {
            Id = contract.Id, ContractCode = contract.ContractCode, BuyerName = contract.BuyerName, SigningDate = contract.SigningDate,
            ExpiryDate = contract.ExpiryDate, Status = contract.Status, HandoverDate = contract.HandoverDate,
            FinalHandoverDocumentRef = contract.FinalHandoverDocumentRef, Notes = contract.Notes, PenaltyTerms = contract.PenaltyTerms,
            CompletedAt = contract.CompletedAt, ClosureReason = contract.ClosureReason, ClosedAt = contract.ClosedAt,
            PrimaryAttachmentId = contract.PrimaryFinalAttachmentId, FinalAttachmentIds = finalAttachments,
            RowVersion = Convert.ToBase64String(contract.RowVersion),
            Items = contract.ContractItems.OrderBy(i => i.Id).Select(OutputContractItemMapping.ToResponse).ToArray()
        };
    }

    public async Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds,
        IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct)
    {
        var fruits = await db.FruitTypes.AsNoTracking().Where(f => fruitIds.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
        var varieties = await db.Varieties.AsNoTracking().Where(v => varietyIds.Contains(v.Id))
            .Select(v => new { v.Id, v.FruitTypeId }).ToDictionaryAsync(v => v.Id, v => v.FruitTypeId, ct);
        return new OutputContractReferences(fruits, units, varieties);
    }

    public async Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct)
    {
        // Same accepted definition as the fulfillment summary: inspected lots only (GBR-29).
        var lots = db.DeliveryLots.AsNoTracking().Where(l => l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId);
        var accepted = await lots.Where(l => l.Status == DeliveryLotStatus.Inspected)
            .GroupBy(l => l.SupplyRequestItem!.ContractItemId)
            .Select(g => new { ItemId = g.Key, Total = g.Sum(l => l.AcceptedQuantity) ?? 0m })
            .ToDictionaryAsync(x => x.ItemId, x => x.Total, ct);
        // AMENDMENT-v0.7: weighed lots still await inspection.
        var pending = await lots.AnyAsync(l => l.Status == DeliveryLotStatus.Delivered || l.Status == DeliveryLotStatus.Received, ct);
        // Cancelled lots never block cancelling the contract (GBR-125, proposal §1).
        var any = pending || await lots.AnyAsync(l => l.Status != DeliveryLotStatus.Cancelled, ct);
        return new OutputContractCompletionState(accepted, pending, any);
    }

    public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) =>
        db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct);

    public async Task<PaginatedList<ContractAmendmentResponse>> GetAmendmentsPagedAsync(
        Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var scope = db.ContractAmendments.AsNoTracking().Where(a => a.OutputContractId == contractId);
        var count = await scope.CountAsync(ct);
        var rows = await scope.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new ContractAmendmentResponse(a.Id, a.ActorId,
                db.Users.IgnoreQueryFilters().Where(u => u.Id == a.ActorId).Select(u => u.FullName).FirstOrDefault(),
                a.OccurredAt, a.Reason, a.PreviousValues, a.NewValues, a.AppendixAttachmentId))
            .ToListAsync(ct);
        return new PaginatedList<ContractAmendmentResponse>(rows, count, pageNumber, pageSize);
    }

    public async Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = ScopeAttachments(contractId);
        var primary = await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId)
            .Select(c => c.PrimaryFinalAttachmentId).SingleOrDefaultAsync(ct);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(a => a.UploadedAt).ThenBy(a => a.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new { a.Id, a.DocumentKind, a.FileName, a.ContentType, a.FileSize, a.UploadedAt })
            .ToListAsync(ct);
        var items = rows.Select(a => new AttachmentMetadataResponse(a.Id, AttachmentDocumentKinds.ToApi(a.DocumentKind), a.FileName,
            a.ContentType, a.FileSize, a.UploadedAt, a.Id == primary)).ToList();
        return new PaginatedList<AttachmentMetadataResponse>(items, count, pageNumber, pageSize);
    }

    // Shipment documents and payment receipts belong to their own record of the contract (GBR-24) but open through the same endpoint.
    public Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct) =>
        ScopeAttachments(contractId).Union(db.Set<Attachment>().AsNoTracking().Where(a =>
                a.DocumentKind == DocumentKind.BuyerShipmentDocument && db.BuyerShipments.Any(s => s.Id == a.EntityId && s.OutputContractId == contractId) ||
                a.DocumentKind == DocumentKind.SettlementPaymentReceipt && db.SettlementStatements.Any(s => s.Id == a.EntityId && s.OutputContractId == contractId)))
            .Where(a => a.Id == attachmentId)
            .Select(a => new ContractAttachmentFile(a.FileUrl, a.FileName)).SingleOrDefaultAsync(ct);

    private IQueryable<Attachment> ScopeAttachments(Guid contractId) =>
        db.Set<Attachment>().AsNoTracking().Where(a => a.EntityType == AttachmentEntityType && a.EntityId == contractId
            && (a.DocumentKind == DocumentKind.ContractDocument || a.DocumentKind == DocumentKind.FinalDeliveryReceipt
                || a.DocumentKind == DocumentKind.ContractAmendment));
}
