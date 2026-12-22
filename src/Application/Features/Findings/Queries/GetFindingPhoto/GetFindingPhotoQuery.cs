using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingPhoto;

public sealed record GetFindingPhotoQuery(
    Guid OrchardId,
    Guid FindingId,
    Guid PhotoId) : IRequest<Result<FindingPhotoStreamResponse>>;
