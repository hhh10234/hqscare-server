using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;

public sealed record GetOrchardBoundaryQuery(Guid OrchardId) : IQuery<Result<BoundaryDto>>;
