using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class PendingCareTaskReadScope
{
    public static IQueryable<CareTask> PlanGeneratedPendingTasks(this IQueryable<CareTask> tasks) =>
        tasks.Where(t => t.IsPlanGenerated && t.Status == CareTaskStatus.PendingScheduling);
}
