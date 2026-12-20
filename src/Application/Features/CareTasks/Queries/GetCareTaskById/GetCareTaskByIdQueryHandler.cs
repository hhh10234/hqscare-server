using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;

internal sealed class GetCareTaskByIdQueryHandler(
    ICareTaskQueries careTaskQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetCareTaskByIdQuery, Result<CareTaskDetailResponse>>
{
    public async Task<Result<CareTaskDetailResponse>> Handle(
        GetCareTaskByIdQuery request,
        CancellationToken ct)
    {
        var todayInVietnam = timeProvider.GetVietnamToday();

        var detail = await careTaskQueries.GetByIdAsync(
            request.Id,
            currentUser.Id,
            todayInVietnam,
            ct);

        if (detail is null)
        {
            return Result.Failure<CareTaskDetailResponse>(CareTaskErrors.NotFound(request.Id));
        }

        return Result.Success(detail);
    }
}
