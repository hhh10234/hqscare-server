using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;

public sealed record GetCareTaskByIdQuery(Guid Id) : IRequest<Result<CareTaskDetailResponse>>;
