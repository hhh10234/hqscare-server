using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;

public sealed record GetOutputContractsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    OutputContractStatus? Status = null,
    DateOnly? SignedFrom = null,
    DateOnly? SignedTo = null) : IQuery<Result<PaginatedList<OutputContractSummaryResponse>>>, IPaginatedQuery;
