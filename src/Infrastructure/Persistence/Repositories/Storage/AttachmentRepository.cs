using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AttachmentRepository(ApplicationDbContext context) : IAttachmentRepository
{
    public async Task AddAsync(Attachment attachment, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        await context.Attachments.AddAsync(attachment, ct);
    }

    public async Task<Attachment?> GetByIdAndTaskIdAsync(Guid id, Guid taskId, CancellationToken ct = default)
    {
        return await context.Attachments
            .FirstOrDefaultAsync(a => a.Id == id && a.EntityType == "CareTask" && a.EntityId == taskId, ct);
    }

    public Task<Guid?> GetSubmittedPhotoWorkerIdAsync(Guid id, Guid taskId, CancellationToken ct = default)
        => WorkerCompletionPhotoEvidence.SubmittedWorkerPhotos(context, taskId)
            .Where(binding => binding.AttachmentId == id)
            .Select(binding => (Guid?)binding.WorkerId)
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Attachment>> GetByIdsAndTaskIdAsync(
        IEnumerable<Guid> ids,
        Guid taskId,
        CancellationToken ct = default)
    {
        var idList = ids.ToList();
        if (idList.Count == 0)
        {
            return [];
        }

        return await context.Attachments
            .Where(a => a.EntityType == "CareTask" && a.EntityId == taskId && idList.Contains(a.Id))
            .ToListAsync(ct);
    }

    public async Task<Attachment?> GetByIdAndEntityAsync(
        Guid id,
        string entityType,
        Guid entityId,
        DocumentKind documentKind,
        CancellationToken ct = default)
    {
        return await context.Attachments
            .AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.Id == id &&
                     a.EntityType == entityType &&
                     a.EntityId == entityId &&
                     a.DocumentKind == documentKind,
                ct);
    }

    public async Task<int> CountByEntityAndKindAsync(
        string entityType,
        Guid entityId,
        DocumentKind documentKind,
        CancellationToken ct = default)
    {
        return await context.Attachments
            .AsNoTracking()
            .CountAsync(
                a => a.EntityType == entityType &&
                     a.EntityId == entityId &&
                     a.DocumentKind == documentKind,
                ct);
    }
}
