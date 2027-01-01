using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.Common;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Mapping;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractQueries(ApplicationDbContext db) : IOutputContractQueries
{
    private const string AttachmentEntityType = "OutputContract";

    public async Task<PaginatedList<OutputContractSummaryResponse>> GetPagedAsync(GetOutputContractsQuery query, CancellationToken ct)
    {
        var contracts = db.OutputContracts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var term = query.SearchTerm.Trim();
            contracts = contracts.Where(c => c.ContractCode.Contains(term) || c.BuyerName.Contains(term));
        }
        if (query.Status is { } status)
        {
            contracts = contracts.Where(c => c.Status == status);
        }
        if (query.SignedFrom is { } from)
        {
            contracts = contracts.Where(c => c.SigningDate >= from);
        }
        if (query.SignedTo is { } to)
        {
            contracts = contracts.Where(c => c.SigningDate <= to);
        }
        var count = await contracts.CountAsync(ct);
        // Contracts signed the same day start with the one recorded last, so a new contract is easy to find.
        var rows = await contracts.OrderByDescending(c => c.SigningDate).ThenByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize)
            .Select(c => new OutputContractSummaryResponse(c.Id, c.ContractCode, c.BuyerName, c.Status, c.SigningDate, c.ExpiryDate))
            .ToListAsync(ct);
        return new PaginatedList<OutputContractSummaryResponse>(rows, count, query.PageNumber, query.PageSize);
    }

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
        var units = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).Select(u => new { u.Id, u.Code }).ToListAsync(ct);
        var varieties = await db.Varieties.AsNoTracking().Where(v => varietyIds.Contains(v.Id))
            .Select(v => new { v.Id, v.FruitTypeId }).ToDictionaryAsync(v => v.Id, v => v.FruitTypeId, ct);
        return new OutputContractReferences(fruits, units.Select(u => u.Id).ToArray(), varieties,
            units.Where(u => HarvestMassUnit.GetConversionFactor(u.Code) is null).Select(u => u.Id).ToArray());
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
        // GBR-156: the amendment keeps the appendix it was made with; the list points at the file that replaced it since then.
        var replacements = await db.ContractDocumentRemovals.AsNoTracking().Where(r => r.OutputContractId == contractId)
            .ToDictionaryAsync(r => r.AttachmentId, r => r.ReplacementAttachmentId, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var appendix = rows[i].AppendixAttachmentId;
            while (appendix is { } current && replacements.TryGetValue(current, out var next))
            {
                appendix = next;
            }
            rows[i] = rows[i] with { AppendixAttachmentId = appendix, AppendixRemoved = appendix is null && rows[i].AppendixAttachmentId is not null };
        }
        return new PaginatedList<ContractAmendmentResponse>(rows, count, pageNumber, pageSize);
    }

    public async Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = ContractDocuments.OfContractItself(db, contractId).AsNoTracking();
        var primary = await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId)
            .Select(c => c.PrimaryFinalAttachmentId).SingleOrDefaultAsync(ct);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(a => db.ContractDocumentRemovals.Any(r => r.AttachmentId == a.Id)).ThenBy(a => a.UploadedAt).ThenBy(a => a.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new
            {
                a.Id, a.DocumentKind, a.FileName, a.ContentType, a.FileSize, a.UploadedAt,
                Removal = db.ContractDocumentRemovals.Where(r => r.AttachmentId == a.Id).Select(r => new
                {
                    r.RemovedAt, r.Reason, Name = db.Users.IgnoreQueryFilters().Where(u => u.Id == r.RemovedBy).Select(u => u.FullName).FirstOrDefault()
                }).FirstOrDefault()
            }).ToListAsync(ct);
        var items = rows.Select(a => new AttachmentMetadataResponse(a.Id, AttachmentDocumentKinds.ToApi(a.DocumentKind), a.FileName,
            a.ContentType, a.FileSize, a.UploadedAt, a.Id == primary)
        {
            RemovedAt = a.Removal?.RemovedAt, RemovedByName = a.Removal?.Name, RemovalReason = a.Removal?.Reason
        }).ToList();
        return new PaginatedList<AttachmentMetadataResponse>(items, count, pageNumber, pageSize);
    }

    // Shipment documents and payment receipts open through the same endpoint; a removed document opens nowhere (GBR-156).
    public Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct) =>
        ContractDocuments.All(db, contractId).AsNoTracking()
            .Where(a => a.Id == attachmentId && !db.ContractDocumentRemovals.Any(r => r.AttachmentId == a.Id))
            .Select(a => new ContractAttachmentFile(a.FileUrl, a.FileName)).SingleOrDefaultAsync(ct);
}
