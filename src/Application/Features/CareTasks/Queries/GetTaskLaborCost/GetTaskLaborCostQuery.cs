using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;

public sealed record GetTaskLaborCostQuery(Guid OrchardId, Guid TaskId) : IQuery<Result<TaskLaborCostDto>>;
