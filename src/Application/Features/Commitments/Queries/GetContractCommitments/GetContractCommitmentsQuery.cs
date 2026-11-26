using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;

public sealed record GetContractCommitmentsQuery(Guid ContractId, Guid? ItemId = null, Guid? OrchardId = null,
    int PageNumber = 1, int PageSize = 20) : IRequest<Result<PaginatedList<OrchardCommitmentDetailDto>>>;
