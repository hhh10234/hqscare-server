using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractAttachmentQueries(ApplicationDbContext db) : IOutputContractAttachmentQueries
{
    private const string EntityType = "OutputContract";

    public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) =>
        db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct);

    public async Task<PaginatedList<AttachmentMetadataDto>> GetPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = Scope(contractId);
        var primary = await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId)
            .Select(c => c.PrimaryFinalAttachmentId).SingleOrDefaultAsync(ct);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(a => a.UploadedAt).ThenBy(a => a.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new { a.Id, a.DocumentKind, a.FileName, a.ContentType, a.FileSize, a.UploadedAt })
            .ToListAsync(ct);
        var items = rows.Select(a => new AttachmentMetadataDto(a.Id, AttachmentDocumentKinds.ToApi(a.DocumentKind), a.FileName,
            a.ContentType, a.FileSize, a.UploadedAt, a.Id == primary)).ToList();
        return new PaginatedList<AttachmentMetadataDto>(items, count, pageNumber, pageSize);
    }

    public Task<ContractAttachmentFile?> FindFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct) =>
        Scope(contractId).Where(a => a.Id == attachmentId)
            .Select(a => new ContractAttachmentFile(a.FileUrl, a.FileName)).SingleOrDefaultAsync(ct);

    private IQueryable<Attachment> Scope(Guid contractId) =>
        db.Set<Attachment>().AsNoTracking().Where(a => a.EntityType == EntityType && a.EntityId == contractId
            && (a.DocumentKind == DocumentKind.ContractDocument || a.DocumentKind == DocumentKind.FinalDeliveryReceipt
                || a.DocumentKind == DocumentKind.ContractAmendment));
}
