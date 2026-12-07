using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;

public sealed record GetContractAmendmentsQuery(Guid Id, int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<ContractAmendmentDto>>>;
