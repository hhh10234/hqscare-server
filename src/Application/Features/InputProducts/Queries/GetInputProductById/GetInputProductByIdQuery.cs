using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;

public sealed record GetInputProductByIdQuery(Guid Id) : IQuery<Result<InputProductResponse>>;
