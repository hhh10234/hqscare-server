using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerReworkProjection
{
    Task<Result> PublishReworkAsync(CareTask task, DateTimeOffset now, CancellationToken ct);
}
