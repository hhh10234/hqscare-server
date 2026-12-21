using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskProgressUpdates;

internal sealed class GetCareTaskProgressUpdatesQueryHandler(ICareTaskQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetCareTaskProgressUpdatesQuery, Result<PaginatedList<CareTaskProgressUpdateResponse>>>
{
    public async Task<Result<PaginatedList<CareTaskProgressUpdateResponse>>> Handle(
        GetCareTaskProgressUpdatesQuery request, CancellationToken ct)
    {
        var page = await queries.GetProgressUpdatesAsync(
            request.Id, currentUser.Id, request.PageNumber, request.PageSize, ct);
        return page is null
            ? Result.Failure<PaginatedList<CareTaskProgressUpdateResponse>>(CareTaskErrors.NotFound(request.Id))
            : Result.Success(page);
    }
}
