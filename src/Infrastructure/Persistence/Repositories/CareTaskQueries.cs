using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareTaskQueries(ApplicationDbContext context) : ICareTaskQueries
{
    public async Task<TaskLaborCostDto?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && t.MemberOrchardId == orchardId)
            .Select(t => new TaskLaborCostDto(
                t.Id,
                t.TaskType,
                t.Status,
                t.ExecutionMethod,
                t.ExecutionDate,
                t.StartedAt,
                t.CompletedAt,
                t.VerifiedAt,
                t.AssignedWorkers
                    .OrderBy(w => w.JoinedAt)
                    .ThenBy(w => w.WorkerId)
                    .Select(w => new TaskLaborCostWorkerDto(w.WorkerId, w.Worker!.Name, w.JoinedAt, w.CompletedAt))
                    .ToList(),
                t.TotalLaborCost,
                t.LaborCostNote,
                t.RowVersion))
            .FirstOrDefaultAsync(ct);
    }
}
