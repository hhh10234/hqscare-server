using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetAllZones;

public sealed record GetAllZonesQuery(Guid OrchardId) : IQuery<Result<ZoneMapListResponse>>;
