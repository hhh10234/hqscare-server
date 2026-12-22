using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PhiEvidenceRepository(ApplicationDbContext context) : IPhiEvidenceRepository
{
    public Task<PhiEvidenceDocument?> GetTrackedAsync(Guid cropSeasonId, Guid evidenceId, CancellationToken ct) =>
        context.PhiEvidenceDocuments.SingleOrDefaultAsync(x => x.CropSeasonId == cropSeasonId && x.Id == evidenceId, ct);

    public Task<PhiEvidenceRevision?> GetRevisionForReviewAsync(Guid evidenceId, int version, CancellationToken ct) =>
        context.PhiEvidenceRevisions.SingleOrDefaultAsync(x => x.DocumentId == evidenceId && x.Version == version, ct);

    public async Task AddDocumentAsync(PhiEvidenceDocument document, CancellationToken ct) =>
        await context.PhiEvidenceDocuments.AddAsync(document, ct);

    public async Task AddRevisionAsync(PhiEvidenceRevision revision, CancellationToken ct) =>
        await context.PhiEvidenceRevisions.AddAsync(revision, ct);
}
