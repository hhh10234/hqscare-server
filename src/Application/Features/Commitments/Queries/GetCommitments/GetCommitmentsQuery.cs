using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitments;

public sealed record GetCommitmentsQuery(Guid OrchardId, Guid? SupplyRequestItemId = null, int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<OutputCommitmentDetailDto>>>;
