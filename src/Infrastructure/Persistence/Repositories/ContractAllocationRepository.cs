using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ContractAllocationRepository(ApplicationDbContext db) : IContractAllocationRepository
{
    public async Task<IReadOnlyList<ContractAllocation>> GetForContractAsync(Guid contractId, CancellationToken ct) =>
        await db.ContractAllocations.Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId).ToListAsync(ct);
    public Task AddRangeAsync(IReadOnlyList<ContractAllocation> allocations, CancellationToken ct) => db.ContractAllocations.AddRangeAsync(allocations, ct);
    public async Task<IReadOnlyDictionary<Guid, Guid>> GetOwnersAsync(IReadOnlyList<Guid> orchardIds, CancellationToken ct) =>
        await db.MemberOrchards.AsNoTracking().Where(o => orchardIds.Contains(o.Id) && o.OwnerId != null)
            .ToDictionaryAsync(o => o.Id, o => o.OwnerId!.Value, ct);
}
