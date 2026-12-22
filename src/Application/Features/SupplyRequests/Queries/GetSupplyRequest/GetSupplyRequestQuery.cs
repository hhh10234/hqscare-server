using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequest;

public sealed record GetSupplyRequestQuery(Guid Id) : IRequest<Result<SupplyRequestDetailResponse>>;
