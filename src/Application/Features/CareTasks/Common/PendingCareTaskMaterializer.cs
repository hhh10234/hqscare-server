using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.CareTasks.Common;

internal sealed class PendingCareTaskMaterializer(
    ICareTaskRepository careTaskRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider)
{
    public async Task<Result<IReadOnlyDictionary<Guid, Guid>>> MaterializeAsync(
        Guid orchardId, Guid seasonId, CropSeasonStage stage, IEnumerable<ExpectedCare> expectedCares,
        DateTimeOffset now, CancellationToken ct)
    {
        var tasks = new List<CareTask>();
        var histories = new List<ChangeHistory>();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var expectedCare in expectedCares.Where(care => care.EnforcementLevel == CareEnforcementLevel.Mandatory))
        {
            var created = CareTask.CreatePendingScheduling(orchardId, seasonId, stage, expectedCare);
            if (created.IsFailure)
            {
                return Result.Failure<IReadOnlyDictionary<Guid, Guid>>(created.Error);
            }

            var task = created.Value;
            tasks.Add(task);
            ids.Add(expectedCare.Id, task.Id);
            histories.Add(ChangeHistory.Create(
                entityType: nameof(CareTask),
                entityId: task.Id,
                action: "Create",
                changedFields: "TaskType,Status,CropSeasonId,CropSeasonStageId,ExpectedCareId,ExpectedCareOccurrenceNumber,IsPlanGenerated",
                oldValues: null,
                newValues: JsonSerializer.Serialize(new
                {
                    TaskType = task.TaskType.ToString(),
                    Status = task.Status.ToString(),
                    task.CropSeasonId,
                    task.CropSeasonStageId,
                    task.ExpectedCareId,
                    task.ExpectedCareOccurrenceNumber,
                    task.IsPlanGenerated
                }),
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: now,
                clientIp: clientIpProvider.ClientIp));
        }

        if (tasks.Count > 0)
        {
            await careTaskRepository.AddRangeAsync(tasks, ct);
            await changeHistoryRepository.AddRangeAsync(histories, ct);
        }

        return Result.Success<IReadOnlyDictionary<Guid, Guid>>(ids);
    }
}
