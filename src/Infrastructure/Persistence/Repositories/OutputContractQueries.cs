using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractQueries(ApplicationDbContext db) : IOutputContractQueries
{
    public Task<OutputContractDetailDto?> GetDetailAsync(Guid id, CancellationToken ct) =>
        db.OutputContracts.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new OutputContractDetailDto
            {
                Id = c.Id, ContractCode = c.ContractCode, BuyerName = c.BuyerName, SigningDate = c.SigningDate,
                ExpiryDate = c.ExpiryDate, Status = c.Status, HandoverDate = c.HandoverDate,
                FinalHandoverDocumentRef = c.FinalHandoverDocumentRef, Notes = c.Notes, CompletedAt = c.CompletedAt,
                ClosureReason = c.ClosureReason, ClosedAt = c.ClosedAt,
                PrimaryAttachmentId = c.PrimaryFinalAttachmentId,
                FinalAttachmentIds = db.Set<Attachment>().Where(a => a.EntityType == "OutputContract" && a.EntityId == c.Id
                        && a.DocumentKind == DocumentKind.FinalDeliveryReceipt)
                    .OrderBy(a => a.UploadedAt).ThenBy(a => a.Id).Select(a => a.Id).ToList(),
                RowVersion = Convert.ToBase64String(c.RowVersion),
                Items = c.ContractItems.OrderBy(i => i.Id).Select(i => new OutputContractItemDto(i.Id, i.FruitTypeId,
                    i.VarietyId, i.UnitId, i.QualityCriteria, i.Grade, i.RequiredQuantity, i.AgreedUnitPrice,
                    i.DeliveryDeadline, i.QuantityDeliveredToBuyer)).ToList()
            }).SingleOrDefaultAsync(ct);

    public async Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds,
        IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct)
    {
        var fruits = await db.FruitTypes.AsNoTracking().Where(f => fruitIds.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
        var varieties = await db.Varieties.AsNoTracking().Where(v => varietyIds.Contains(v.Id))
            .Select(v => new { v.Id, v.FruitTypeId }).ToDictionaryAsync(v => v.Id, v => v.FruitTypeId, ct);
        return new OutputContractReferences(fruits, units, varieties);
    }
}
