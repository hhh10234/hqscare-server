using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;

public sealed record GetCareTaskPhotoQuery(Guid TaskId, Guid PhotoId)
    : IRequest<Result<CareTaskPhotoStreamDto>>;
