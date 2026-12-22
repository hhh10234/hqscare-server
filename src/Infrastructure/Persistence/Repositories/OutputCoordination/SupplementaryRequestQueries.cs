using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplementaryRequestQueries(ApplicationDbContext db, IMapper mapper) : ISupplementaryRequestQueries
{
    public Task<SupplementaryRequestDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct) =>
        db.SupplementaryRequests.AsNoTracking().Where(r => r.Id == id && (representative || r.MemberOrchard!.OwnerId == actorId))
            .ProjectTo<SupplementaryRequestDetailResponse>(mapper.ConfigurationProvider).SingleOrDefaultAsync(ct);

    public async Task<PaginatedList<SupplementaryRequestDetailResponse>> GetPagedAsync(Guid actorId, bool representative, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.SupplementaryRequests.AsNoTracking().Where(r => representative || r.MemberOrchard!.OwnerId == actorId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .ProjectTo<SupplementaryRequestDetailResponse>(mapper.ConfigurationProvider).ToListAsync(ct);
        return new PaginatedList<SupplementaryRequestDetailResponse>(items, count, pageNumber, pageSize);
    }
}
