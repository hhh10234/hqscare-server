using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardQueries(ApplicationDbContext context)
    : IMemberOrchardQueries
{
    private static readonly Expression<Func<MemberOrchard, MemberOrchardDetailDto>> DetailProjection = o => new(
        o.Id, EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode), o.OrchardName,
        o.Address, o.ApproximateArea, o.ContactInformation, o.Status, o.RowVersion);

    public async Task<PaginatedList<MemberOrchardDto>> GetAvailableOrchardsPagedAsync(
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
            .Select(o => new MemberOrchardDto(
                o.Id, EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode), o.OrchardName,
                o.Address, o.ApproximateArea, o.ContactInformation, o.Status.ToString(), o.OwnerId, o.RowVersion))
            .ToListAsync(ct);

        return new PaginatedList<MemberOrchardDto>(items, count, pageNumber, pageSize);
    }

    public async Task<MemberOrchardDetailDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(DetailProjection)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<MemberOrchardDetailDto>> GetPagedListAsync(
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
            query = query.Where(o => EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode).Contains(term) ||
                o.OrchardName.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Skip((int)offset).Take(pageSize)
            .Select(DetailProjection).ToListAsync(ct);
        return new PaginatedList<MemberOrchardDetailDto>(items, count, pageNumber, pageSize);
    }
}
