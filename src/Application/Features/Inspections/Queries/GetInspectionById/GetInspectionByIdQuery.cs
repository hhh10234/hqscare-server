using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionById;

public sealed record GetInspectionByIdQuery(Guid OrchardId, Guid InspectionId) : IRequest<Result<InspectionDetailResponse>>;
