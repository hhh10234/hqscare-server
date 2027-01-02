using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.ProtocolCompliance.Common;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;

internal sealed class GetProtocolComplianceReportQueryHandler(
    IProtocolComplianceQueries queries,
    TimeProvider clock) : IRequestHandler<GetProtocolComplianceReportQuery, Result<ProtocolComplianceReportResponse>>
{
    public async Task<Result<ProtocolComplianceReportResponse>> Handle(
        GetProtocolComplianceReportQuery request,
        CancellationToken cancellationToken)
    {
        var todayVn = clock.GetVietnamToday();
        var lookaheadDays = Math.Clamp(request.LookaheadDays <= 0 ? 7 : request.LookaheadDays, 1, 30);

        var (periodStart, periodEnd) = ProtocolCompliancePeriod.Resolve(todayVn, request.PeriodStart, request.PeriodEnd);
        var report = await queries.GetComplianceReportAsync(
            todayVn,
            periodStart,
            periodEnd,
            lookaheadDays,
            request.VarietyId,
            request.MemberOrchardId,
            request.SeasonStatus,
            request.VarietyLifecycleId,
            cancellationToken);

        return Result.Success(report);
    }
}
