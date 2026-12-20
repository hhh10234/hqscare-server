using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplementaryRequestQueries(ApplicationDbContext db) : ISupplementaryRequestQueries
{
    private static readonly Expression<Func<SupplementaryRequest, SupplementaryRequestDetailDto>> _projection = r =>
        new SupplementaryRequestDetailDto(r.Id, r.ContractItemId, r.MemberOrchardId, r.AdditionalQuantity, r.RequestDate,
            r.DeliveryDeadline, r.Status, r.ResponseInformation, r.Notes)
        { ResponseStatus = r.ResponseStatus, ResponseDeadline = r.ResponseDeadline, DeclineReason = r.DeclineReason };
    public Task<SupplementaryRequestDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct) =>
        db.SupplementaryRequests.AsNoTracking().Where(r => r.Id == id && (representative || r.MemberOrchard!.OwnerId == actorId))
            .Select(_projection).SingleOrDefaultAsync(ct);
    public async Task<PaginatedList<SupplementaryRequestDetailDto>> GetPagedAsync(Guid actorId, bool representative, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.SupplementaryRequests.AsNoTracking().Where(r => representative || r.MemberOrchard!.OwnerId == actorId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(_projection).ToListAsync(ct);
        return new PaginatedList<SupplementaryRequestDetailDto>(items, count, pageNumber, pageSize);
    }
}
