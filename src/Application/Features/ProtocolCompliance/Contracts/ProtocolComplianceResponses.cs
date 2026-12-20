using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.ProtocolCompliance.Contracts;

public sealed record ProtocolComplianceOverviewResponse(
    int PublishedProtocolsCount,
    int TotalAdoptionsCount,
    int PendingAcknowledgmentCount,
    int AdoptedCount,
    int SupersededAdoptionCount,
    int ActiveSeasonsCount,
    int UpcomingMandatoryItemsCount,
    int OverdueMandatoryItemsCount,
    int PendingExceptionsCount,
    int ApprovedExceptionsCount,
    int PhiWarningsCount,
    decimal? OverallMandatoryComplianceRatePercent,
    int DueMandatoryOccurrencesCount,
    int VerifiedMandatoryOccurrencesCount,
    int ApprovedMandatoryOccurrenceExceptionsCount,
    bool OccurrenceHistoryComplete);

public sealed record ProtocolAdoptionReportItemResponse(
    Guid AdoptionId,
    Guid VarietyLifecycleId,
    string ProtocolCode,
    string ProtocolName,
    int VersionNumber,
    Guid VarietyId,
    string VarietyName,
    Guid MemberOrchardId,
    string OrchardName,
    Guid OwnerUserId,
    string OwnerFullName,
    ProtocolAdoptionStatus AdoptionStatus,
    DateTimeOffset AssignedAt,
    DateTimeOffset? AcknowledgedAt,
    Guid? FirstAppliedCropSeasonId);

public sealed record UpcomingMandatoryCareItemResponse(
    Guid ExpectedCareId,
    Guid CropSeasonId,
    string SeasonName,
    Guid CropSeasonStageId,
    string StageName,
    Guid MemberOrchardId,
    string OrchardName,
    Guid AssignedOwnerUserId,
    string AssignedOwnerFullName,
    Guid CareActionId,
    string CareType,
    string? VietGapCriterionCode,
    CareEnforcementLevel EnforcementLevel,
    DateOnly ExpectedDate,
    DateOnly DueWindowStart,
    DateOnly DueWindowEnd,
    ExpectedCareComplianceStatus ComplianceStatus,
    bool IsOverdue);

public sealed record ProtocolDeviationSummaryItemResponse(
    Guid AdjustmentId,
    Guid CropSeasonId,
    string SeasonName,
    Guid MemberOrchardId,
    string OrchardName,
    string OwnerFullName,
    Guid CareActionId,
    string CareType,
    CareEnforcementLevel EnforcementLevel,
    string BaselineRuleSnapshot,
    string OriginalRule,
    string AdjustedRule,
    string Reason,
    DateOnly EffectiveDate,
    CarePlanDeviationClassification DeviationClassification,
    CarePlanAdjustmentApprovalStatus ApprovalStatus,
    CarePlanAdjustmentStatus AdjustmentStatus,
    DateTimeOffset? ReviewedAt,
    string? ReviewerCredentialRef,
    DateTimeOffset? AppliedAt);

public sealed record PhiWarningReportItemResponse(
    Guid HarvestRecordId,
    Guid CropSeasonId,
    string SeasonName,
    Guid MemberOrchardId,
    string OrchardName,
    Guid ZoneId,
    string ZoneName,
    DateOnly HarvestDate,
    string PhiWarningDetails);

public sealed record OrchardProtocolComplianceSummaryResponse(
    Guid MemberOrchardId,
    string OrchardName,
    Guid OwnerUserId,
    string OwnerFullName,
    int PendingAcknowledgmentCount,
    int AdoptedCount,
    int SeasonsCount,
    int TotalMandatoryItemsCount,
    int CompletedMandatoryItemsCount,
    int OverdueMandatoryItemsCount,
    int ExceptionApprovedCount,
    int PendingExceptionsCount,
    int PhiWarningsCount,
    decimal? ComplianceRatePercent,
    bool OccurrenceHistoryComplete);

public sealed record ProtocolComplianceReportResponse(
    DateOnly AsOfDate,
    int LookaheadDays,
    Guid? VarietyId,
    Guid? MemberOrchardId,
    CropSeasonStatus? SeasonStatus,
    ProtocolComplianceOverviewResponse Overview,
    IReadOnlyList<ProtocolAdoptionReportItemResponse> Adoptions,
    IReadOnlyList<UpcomingMandatoryCareItemResponse> UpcomingMandatoryCareItems,
    IReadOnlyList<ProtocolDeviationSummaryItemResponse> Deviations,
    IReadOnlyList<PhiWarningReportItemResponse> PhiWarnings,
    IReadOnlyList<OrchardProtocolComplianceSummaryResponse> OrchardSummaries,
    DateOnly PeriodStart,
    DateOnly PeriodEnd);

public sealed record OrchardProtocolComplianceDetailResponse(
    Guid MemberOrchardId,
    string OrchardName,
    Guid OwnerUserId,
    string OwnerFullName,
    DateOnly AsOfDate,
    int LookaheadDays,
    OrchardProtocolComplianceSummaryResponse Summary,
    IReadOnlyList<ProtocolAdoptionReportItemResponse> Adoptions,
    IReadOnlyList<UpcomingMandatoryCareItemResponse> MandatoryCareItems,
    IReadOnlyList<ProtocolDeviationSummaryItemResponse> Deviations,
    IReadOnlyList<PhiWarningReportItemResponse> PhiWarnings,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    IReadOnlyList<MandatoryCareOccurrenceResponse> DueMandatoryOccurrences);

public sealed record MandatoryCareOccurrenceResponse(
    Guid ExpectedCareId,
    int OccurrenceNumber,
    Guid CropSeasonId,
    Guid CropSeasonStageId,
    Guid CareActionId,
    DateOnly ExpectedDate,
    DateOnly DueDate,
    ExpectedCareComplianceStatus ComplianceStatus,
    Guid? VerifiedCareTaskId,
    DateTimeOffset? VerifiedAt);
