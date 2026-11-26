using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Repositories;

public interface IAttachmentRepository
{
    Task AddAsync(Attachment attachment, CancellationToken ct = default);

    Task<Attachment?> GetByIdAndTaskIdAsync(Guid id, Guid taskId, CancellationToken ct = default);

    Task<IReadOnlyList<Attachment>> GetByIdsAndTaskIdAsync(IEnumerable<Guid> ids, Guid taskId, CancellationToken ct = default);

    Task<Attachment?> GetByIdAndEntityAsync(
        Guid id,
        string entityType,
        Guid entityId,
        DocumentKind documentKind,
        CancellationToken ct = default);

    Task<int> CountByEntityAndKindAsync(
        string entityType,
        Guid entityId,
        DocumentKind documentKind,
        CancellationToken ct = default);
}
