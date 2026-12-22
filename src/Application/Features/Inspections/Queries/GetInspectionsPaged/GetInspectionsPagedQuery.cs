using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;

public sealed record GetInspectionsPagedQuery(
    Guid OrchardId,
    int PageNumber = 1,
    int PageSize = 20,
    string? Scope = null,
    string? Result = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null)
    : IRequest<Result<PaginatedList<InspectionSummaryResponse>>>, IPaginatedQuery;
