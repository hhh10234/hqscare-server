using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolDeviationDetail;

internal sealed class GetProtocolDeviationDetailQueryHandler(IProtocolComplianceQueries queries)
    : IRequestHandler<GetProtocolDeviationDetailQuery, Result<ProtocolDeviationSummaryItemResponse>>
{
    public async Task<Result<ProtocolDeviationSummaryItemResponse>> Handle(
        GetProtocolDeviationDetailQuery request, CancellationToken cancellationToken)
    {
        var detail = await queries.GetDeviationDetailAsync(request.AdjustmentId, cancellationToken);
        return detail is null
            ? Result.Failure<ProtocolDeviationSummaryItemResponse>(CarePlanAdjustmentErrors.NotFound(request.AdjustmentId))
            : Result.Success(detail);
    }
}
