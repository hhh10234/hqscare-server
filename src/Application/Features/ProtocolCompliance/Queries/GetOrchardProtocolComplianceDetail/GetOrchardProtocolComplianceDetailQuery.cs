using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetOrchardProtocolComplianceDetail;

public sealed record GetOrchardProtocolComplianceDetailQuery(
    Guid MemberOrchardId,
    CropSeasonStatus? SeasonStatus = null,
    int LookaheadDays = 7,
    DateOnly? PeriodStart = null,
    DateOnly? PeriodEnd = null,
    Guid? VarietyId = null,
    Guid? VarietyLifecycleId = null) : IQuery<Result<OrchardProtocolComplianceDetailResponse>>;
