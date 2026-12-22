using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InspectionResultRepository(ApplicationDbContext context)
    : IInspectionResultRepository
{
    public async Task<InspectionResult?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InspectionResults.AsTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<bool> HasFindingsAsync(Guid id, CancellationToken ct = default) =>
        context.Findings.AnyAsync(finding => finding.InspectionResultId == id, ct);

    public void TrackFindingLink(InspectionResult inspection) =>
        context.Entry(inspection).Property(value => value.InspectionDate).IsModified = true;

    public async Task AddAsync(InspectionResult inspectionResult, CancellationToken ct = default)
    {
        await context.InspectionResults.AddAsync(inspectionResult, ct);
    }
}
