using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.ProtocolCompliance.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetOrchardProtocolComplianceDetail;

public sealed record GetOrchardProtocolComplianceDetailQuery(
    Guid MemberOrchardId,
    CropSeasonStatus? SeasonStatus = null,
    int LookaheadDays = 7,
    DateOnly? PeriodStart = null,
    DateOnly? PeriodEnd = null) : IQuery<Result<OrchardProtocolComplianceDetailDto>>;

public sealed class GetOrchardProtocolComplianceDetailQueryValidator
    : AbstractValidator<GetOrchardProtocolComplianceDetailQuery>
{
    public GetOrchardProtocolComplianceDetailQueryValidator()
    {
        RuleFor(x => x.MemberOrchardId)
            .NotEmpty()
            .WithErrorCode(ProtocolComplianceValidationCodes.OrchardIdRequired);

        RuleFor(x => x.SeasonStatus)
            .IsInEnum()
            .When(x => x.SeasonStatus.HasValue)
            .WithErrorCode(ProtocolComplianceValidationCodes.SeasonStatusInvalidValue);

        RuleFor(x => x.PeriodEnd)
            .Must((request, end) => end is null || request.PeriodStart is null || end >= request.PeriodStart)
            .WithErrorCode(ProtocolComplianceValidationCodes.PeriodEndBeforeStart);
    }
}

internal sealed class GetOrchardProtocolComplianceDetailQueryHandler(
    IProtocolComplianceQueries queries,
    TimeProvider clock)
    : IRequestHandler<GetOrchardProtocolComplianceDetailQuery, Result<OrchardProtocolComplianceDetailDto>>
{
    public async Task<Result<OrchardProtocolComplianceDetailDto>> Handle(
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
            cancellationToken);

        return detail is null
            ? Result.Failure<OrchardProtocolComplianceDetailDto>(MemberOrchardErrors.NotFound(request.MemberOrchardId))
            : Result.Success(detail);
    }
}
