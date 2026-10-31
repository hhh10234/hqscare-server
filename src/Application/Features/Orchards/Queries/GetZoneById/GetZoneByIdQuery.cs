using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetZoneById;

public sealed record GetZoneByIdQuery(Guid OrchardId, Guid ZoneId) : IQuery<Result<ZoneDto>>;
