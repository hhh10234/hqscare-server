using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardQueries(ApplicationDbContext context, IMapper mapper)
    : IMemberOrchardQueries
{

    public async Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
        Guid ownerId, int pageNumber, int pageSize, string? searchTerm,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == ownerId);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(o => o.OrchardName.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Skip((int)offset).Take(pageSize)
            .Select(o => new OwnedOrchardResponse(
                o.Id, o.OrchardName, o.Address, o.Status, o.Boundary != null))
            .ToListAsync(ct);
        return new PaginatedList<OwnedOrchardResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
        int pageNumber, int pageSize, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.MemberOrchards.AsNoTracking()
            .Where(o => o.Status == OrchardStatus.Active && o.OwnerId == null);
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Skip((int)offset).Take(pageSize)
            .ProjectTo<MemberOrchardResponse>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new PaginatedList<MemberOrchardResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .Where(o => o.Id == id)
            .ProjectTo<MemberOrchardDetailResponse>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.MemberOrchards.AsNoTracking();
        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(o => o.OrchardName.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Skip((int)offset).Take(pageSize)
            .ProjectTo<MemberOrchardDetailResponse>(mapper.ConfigurationProvider).ToListAsync(ct);
        return new PaginatedList<MemberOrchardDetailResponse>(items, count, pageNumber, pageSize);
    }
}
