using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.ProtocolCompliance.Common;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetOrchardProtocolComplianceDetail;

internal sealed class GetOrchardProtocolComplianceDetailQueryHandler(
    IProtocolComplianceQueries queries,
    TimeProvider clock)
    : IRequestHandler<GetOrchardProtocolComplianceDetailQuery, Result<OrchardProtocolComplianceDetailResponse>>
{
    public async Task<Result<OrchardProtocolComplianceDetailResponse>> Handle(
        GetOrchardProtocolComplianceDetailQuery request,
        CancellationToken cancellationToken)
    {
        var todayVn = clock.GetVietnamToday();
        var lookaheadDays = Math.Clamp(request.LookaheadDays <= 0 ? 7 : request.LookaheadDays, 1, 30);

        var (periodStart, periodEnd) = ProtocolCompliancePeriod.Resolve(todayVn, request.PeriodStart, request.PeriodEnd);
        var detail = await queries.GetOrchardComplianceDetailAsync(
            request.MemberOrchardId,
            todayVn,
            periodStart,
            periodEnd,
            lookaheadDays,
            request.SeasonStatus,
            request.VarietyId,
            request.VarietyLifecycleId,
            cancellationToken);

        return detail is null
            ? Result.Failure<OrchardProtocolComplianceDetailResponse>(MemberOrchardErrors.NotFound(request.MemberOrchardId))
            : Result.Success(detail);
    }
}
