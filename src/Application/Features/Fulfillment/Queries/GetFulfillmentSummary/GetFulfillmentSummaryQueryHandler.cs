using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Fulfillment.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentSummary;

internal sealed class GetFulfillmentSummaryQueryHandler(IFulfillmentQueries queries, TimeProvider clock)
    : IRequestHandler<GetFulfillmentSummaryQuery, Result<FulfillmentSummaryDto>>
{
    public async Task<Result<FulfillmentSummaryDto>> Handle(GetFulfillmentSummaryQuery request, CancellationToken cancellationToken)
    {
        var summary = await queries.GetSummaryAsync(request.ContractId, request.ItemId, clock.GetVietnamToday(), cancellationToken);
        return summary is null
            ? Result.Failure<FulfillmentSummaryDto>(OutputContractErrors.NotFound(request.ContractId))
            : Result.Success(summary);
    }
}
