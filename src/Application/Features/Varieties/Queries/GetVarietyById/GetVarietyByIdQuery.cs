using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyById;

public sealed record GetVarietyByIdQuery(Guid Id) : IQuery<Result<VarietyResponse>>;
