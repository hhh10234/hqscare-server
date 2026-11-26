using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequests;

public sealed record GetSupplyRequestsQuery(SupplyRequestStatus? Status = null, int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<SupplyRequestDetailDto>>>;
