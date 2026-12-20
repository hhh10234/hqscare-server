using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Units.Queries.GetUnitById;

public sealed record GetUnitByIdQuery(Guid Id) : IQuery<Result<UnitResponse>>;
