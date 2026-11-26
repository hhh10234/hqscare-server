using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequest;

public sealed record GetSupplyRequestQuery(Guid Id) : IRequest<Result<SupplyRequestDetailDto>>;
