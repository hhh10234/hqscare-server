using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;

public sealed record GetInputHandoverLinesQuery(Guid Id, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<InputHandoverLineResponse>>>, IPaginatedQuery;
