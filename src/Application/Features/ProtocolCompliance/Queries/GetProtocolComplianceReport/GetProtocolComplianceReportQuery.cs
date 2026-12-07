using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.ProtocolCompliance.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;

public sealed record GetProtocolComplianceReportQuery(
    Guid? VarietyId = null,
    Guid? MemberOrchardId = null,
    CropSeasonStatus? SeasonStatus = null,
    int LookaheadDays = 7,
    DateOnly? PeriodStart = null,
    DateOnly? PeriodEnd = null) : IQuery<Result<ProtocolComplianceReportDto>>;

public sealed class GetProtocolComplianceReportQueryValidator : AbstractValidator<GetProtocolComplianceReportQuery>
{
    public GetProtocolComplianceReportQueryValidator()
    {
        RuleFor(x => x.SeasonStatus)
            .IsInEnum()
            .When(x => x.SeasonStatus.HasValue)
            .WithErrorCode(ProtocolComplianceValidationCodes.SeasonStatusInvalidValue);

        RuleFor(x => x.PeriodEnd)
            .Must((request, end) => end is null || request.PeriodStart is null || end >= request.PeriodStart)
            .WithErrorCode(ProtocolComplianceValidationCodes.PeriodEndBeforeStart);
    }
}

internal sealed class GetProtocolComplianceReportQueryHandler(
    IProtocolComplianceQueries queries,
    TimeProvider clock) : IRequestHandler<GetProtocolComplianceReportQuery, Result<ProtocolComplianceReportDto>>
{
    public async Task<Result<ProtocolComplianceReportDto>> Handle(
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
            cancellationToken);

        return Result.Success(report);
    }
}
