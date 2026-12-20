using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;

public sealed record GetFruitTypeByIdQuery(Guid Id) : IQuery<Result<FruitTypeResponse>>;
