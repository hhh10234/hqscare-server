using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.ProtocolCompliance;

public interface IProtocolComplianceQueries
{
    Task<ProtocolComplianceReportResponse> GetComplianceReportAsync(
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        int lookaheadDays,
        Guid? varietyId,
        Guid? memberOrchardId,
        CropSeasonStatus? seasonStatus,
        CancellationToken cancellationToken = default);

    Task<OrchardProtocolComplianceDetailResponse?> GetOrchardComplianceDetailAsync(
        Guid memberOrchardId,
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        int lookaheadDays,
        CropSeasonStatus? seasonStatus,
        CancellationToken cancellationToken = default);
}
