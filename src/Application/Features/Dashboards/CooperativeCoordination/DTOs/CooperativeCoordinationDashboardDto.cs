namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;

public sealed record CooperativeCoordinationDashboardDto(
    DateOnly AsOfDate,
    CooperativeInputDemandKpiDto InputDemandSummary,
    BoundedIndicatorSectionDto<CooperativeCampaignSummaryDto> ActiveCampaigns,
    BoundedIndicatorSectionDto<CooperativeContractSummaryDto> OutputContracts,
    BoundedIndicatorSectionDto<CooperativeSupplementaryRequestSummaryDto> OpenSupplementaryRequests,
    BoundedIndicatorSectionDto<PublishedSeasonSummaryDto> PublishedSummaries,
    BoundedIndicatorSectionDto<UnpublishedOrchardSummaryDto> UnpublishedOrchards,
    ProtocolGovernanceSummaryDto? ProtocolGovernance = null);

public sealed record ProtocolGovernanceSummaryDto(
    int PublishedProtocolsCount,
    int PendingAdoptionAcknowledgmentsCount,
    int UpcomingMandatoryCareCount,
    int OverdueMandatoryCareCount,
    int PendingProtocolExceptionsCount,
    int ActivePhiWarningsCount);

public sealed record CooperativeCampaignItemDemandSummaryDto(
    Guid CampaignItemId,
    string ProductName,
    string UnitName,
    decimal TotalRequestedQuantity,
    decimal TotalAllocatedQuantity,
    decimal TotalPurchasedQuantity,
    decimal TotalReceivedQuantity,
    decimal TotalHandedOverQuantity = 0m,
    decimal TotalConfirmedReceivedQuantity = 0m,
    Guid? CampaignId = null,
    string? CampaignName = null);

public sealed record CooperativeInputDemandKpiDto(
    int TotalCampaignsCount,
    int TotalParticipatingOrchardsCount,
    int TotalItemsCount,
    IReadOnlyList<CooperativeCampaignItemDemandSummaryDto> ItemDemands);

public sealed record BoundedIndicatorSectionDto<T>(
    int TotalCount,
    IReadOnlyList<T> Items);

public sealed record CooperativeCampaignSummaryDto(
    Guid Id,
    string CampaignName,
    string Status,
    DateOnly RegistrationStartDate,
    DateOnly RegistrationEndDate,
    int TotalDemandsCount);

public sealed record CooperativeContractSummaryDto(
    Guid Id,
    string ContractNumber,
    string BuyerName,
    string Status,
    DateOnly ContractDate,
    DateOnly DeliveryDeadline,
    decimal TotalContractedQuantity,
    decimal TotalAcceptedQuantity);

public sealed record CooperativeSupplementaryRequestSummaryDto(
    Guid Id,
    Guid ContractItemId,
    string Status,
    decimal RequestedQuantity,
    decimal? ApprovedQuantity,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record PublishedSeasonSummaryDto(
    Guid SummaryId,
    Guid CropSeasonId,
    string SeasonName,
    string OrchardName,
    decimal TotalYieldKg,
    DateOnly PublicationDate,
    DateTimeOffset PublishedAt);

public sealed record UnpublishedOrchardSummaryDto(
    Guid OrchardId,
    string OrchardName);

public sealed record CooperativeIndicatorItemDto(
    string Indicator,
    Guid Id,
    string Title,
    string Status,
    DateOnly? Date,
    string? Subtitle,
    string? AdditionalInfo,
    CooperativeCampaignItemDemandSummaryDto? ItemMetrics = null);
