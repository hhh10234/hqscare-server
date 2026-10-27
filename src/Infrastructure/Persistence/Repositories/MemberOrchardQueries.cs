using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MemberOrchardQueries(ApplicationDbContext context, IMapper mapper)
    : IMemberOrchardQueries
{
    public async Task<MemberOrchardDetailDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.MemberOrchards.AsNoTracking()
            .Where(o => o.Id == id)
            .ProjectTo<MemberOrchardDetailDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct);
    }
}
