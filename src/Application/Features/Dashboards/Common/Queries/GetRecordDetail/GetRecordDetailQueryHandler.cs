using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Dashboards.Common.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.Common.Queries.GetRecordDetail;

internal sealed class GetRecordDetailQueryHandler(
    IRecordDetailQueries recordDetailQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetRecordDetailQuery, Result<SafeRecordDetailDto>>
{
    public async Task<Result<SafeRecordDetailDto>> Handle(
        GetRecordDetailQuery request, CancellationToken cancellationToken)
    {
        var normalizedType = RecordTypeWhitelist.Normalize(request.RecordType);
        if (normalizedType is null)
        {
            return Result.Failure<SafeRecordDetailDto>(DashboardErrors.NotFound(request.RecordType, request.RecordId));
        }

        var isHtx = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var detail = await recordDetailQueries.GetRecordDetailAsync(
            normalizedType, request.RecordId, currentUser.Id, isHtx, cancellationToken);

        if (detail is null)
        {
            return Result.Failure<SafeRecordDetailDto>(DashboardErrors.NotFound(request.RecordType, request.RecordId));
        }

        return Result.Success(detail);
    }
}
