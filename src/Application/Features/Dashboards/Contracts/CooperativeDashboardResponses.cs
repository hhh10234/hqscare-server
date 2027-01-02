namespace HQSCare.Application.Features.Dashboards.Contracts;

public sealed record CooperativeCoordinationDashboardResponse(
    DateOnly AsOfDate,
    CooperativeInputDemandKpiResponse InputDemandSummary,
    BoundedIndicatorSectionResponse<CooperativeCampaignSummaryResponse> ActiveCampaigns,
    BoundedIndicatorSectionResponse<CooperativeContractSummaryResponse> OutputContracts,
    BoundedIndicatorSectionResponse<CooperativeSupplementaryRequestSummaryResponse> OpenSupplementaryRequests,
    BoundedIndicatorSectionResponse<PublishedSeasonSummaryResponse> PublishedSummaries,
    BoundedIndicatorSectionResponse<UnpublishedOrchardSummaryResponse> UnpublishedOrchards,
    ProtocolGovernanceSummaryResponse? ProtocolGovernance = null);

public sealed record ProtocolGovernanceSummaryResponse(
    int PublishedProtocolsCount,
    int PendingAdoptionAcknowledgmentsCount,
    int UpcomingMandatoryCareCount,
    int OverdueMandatoryCareCount,
    int PendingProtocolExceptionsCount,
    int ActivePhiWarningsCount);

public sealed record CooperativeCampaignItemDemandSummaryResponse(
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

public sealed record CooperativeInputDemandKpiResponse(
    int TotalCampaignsCount,
    int TotalParticipatingOrchardsCount,
    int TotalItemsCount,
    IReadOnlyList<CooperativeCampaignItemDemandSummaryResponse> ItemDemands);

public sealed record CooperativeCampaignSummaryResponse(
    Guid Id,
    string CampaignName,
    string Status,
    DateOnly? RegistrationStartDate,
    DateOnly RegistrationEndDate,
    int TotalDemandsCount);

public sealed record CooperativeContractSummaryResponse(
    Guid Id,
    string ContractNumber,
    string BuyerName,
    string Status,
    DateOnly ContractDate,
    DateOnly DeliveryDeadline,
    ContractProgressResponse Progress);

public sealed record ContractProgressResponse(
    int TotalItemsCount,
    int FulfilledItemsCount,
    IReadOnlyList<ContractItemProgressResponse> Items);

public sealed record ContractItemProgressResponse(
    Guid ContractItemId,
    Guid FruitTypeId,
    Guid? VarietyId,
    string QualityCriteria,
    Guid UnitId,
    string UnitName,
    decimal RequiredQuantity,
    decimal AcceptedQuantity,
    decimal ShortfallQuantity,
    DateOnly DeliveryDeadline);

public sealed record CooperativeSupplementaryRequestSummaryResponse(
    Guid Id,
    Guid ContractItemId,
    string Status,
    decimal RequestedQuantity,
    decimal? ApprovedQuantity,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record PublishedSeasonSummaryResponse(
    Guid SummaryId,
    Guid CropSeasonId,
    string SeasonName,
    string OrchardName,
    decimal TotalYieldKg,
    DateOnly PublicationDate,
    DateTimeOffset PublishedAt);

public sealed record UnpublishedOrchardSummaryResponse(
    Guid OrchardId,
    string OrchardName);

public sealed record CooperativeIndicatorItemResponse(
    string Indicator,
    Guid Id,
    string Title,
    string Status,
    DateOnly? Date,
    string? Subtitle,
    string? AdditionalInfo,
    CooperativeCampaignItemDemandSummaryResponse? ItemMetrics = null,
    ContractProgressResponse? ContractProgress = null);
