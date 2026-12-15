using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;

public sealed record GetTaskLaborCostQuery(Guid OrchardId, Guid TaskId) : IQuery<Result<TaskLaborCostResponse>>;
