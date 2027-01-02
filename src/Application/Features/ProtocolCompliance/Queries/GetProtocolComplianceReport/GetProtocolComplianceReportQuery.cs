using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;

public sealed record GetProtocolComplianceReportQuery(
    Guid? VarietyId = null,
    Guid? MemberOrchardId = null,
    CropSeasonStatus? SeasonStatus = null,
    int LookaheadDays = 7,
    DateOnly? PeriodStart = null,
    DateOnly? PeriodEnd = null,
    Guid? VarietyLifecycleId = null) : IQuery<Result<ProtocolComplianceReportResponse>>;
