using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// Every document that belongs to one contract: its own ones, the delivery notes of its shipments and its payment receipts (GBR-24).
internal static class ContractDocuments
{
    private const string ContractEntityType = "OutputContract";

    public static IQueryable<Attachment> OfContractItself(ApplicationDbContext db, Guid contractId) =>
        db.Set<Attachment>().Where(a => a.EntityType == ContractEntityType && a.EntityId == contractId
            && (a.DocumentKind == DocumentKind.ContractDocument || a.DocumentKind == DocumentKind.FinalDeliveryReceipt
                || a.DocumentKind == DocumentKind.ContractAmendment));

    public static IQueryable<Attachment> All(ApplicationDbContext db, Guid contractId) =>
        OfContractItself(db, contractId).Union(db.Set<Attachment>().Where(a =>
            a.DocumentKind == DocumentKind.BuyerShipmentDocument && db.BuyerShipments.Any(s => s.Id == a.EntityId && s.OutputContractId == contractId) ||
            a.DocumentKind == DocumentKind.SettlementPaymentReceipt && db.SettlementStatements.Any(s => s.Id == a.EntityId && s.OutputContractId == contractId)));
}

internal sealed class ContractDocumentStore(ApplicationDbContext db) : IContractDocumentStore
{
    public async Task<ContractDocument?> FindAsync(Guid contractId, Guid attachmentId, CancellationToken ct)
    {
        var attachment = await ContractDocuments.All(db, contractId).AsNoTracking().SingleOrDefaultAsync(a => a.Id == attachmentId, ct);
        return attachment is null
            ? null
            : new ContractDocument(attachment, await db.ContractDocumentRemovals.AnyAsync(r => r.AttachmentId == attachmentId, ct));
    }

    public async Task AddRemovalAsync(ContractDocumentRemoval removal, CancellationToken ct) => await db.ContractDocumentRemovals.AddAsync(removal, ct);
}
