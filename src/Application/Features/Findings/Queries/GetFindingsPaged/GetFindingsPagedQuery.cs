using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;

public sealed record GetFindingsPagedQuery(
    Guid OrchardId,
    int PageNumber = 1,
    int PageSize = 20,
    string? Status = null,
    bool? IsUnresolved = null,
    string? AffectedScope = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null)
    : IRequest<Result<PaginatedList<FindingSummaryResponse>>>, IPaginatedQuery;
