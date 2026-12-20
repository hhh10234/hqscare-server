using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination;

public interface IInputCoordinationQueries
{
    Task<Result<PaginatedList<CampaignSummaryResponse>>> GetCampaignsAsync(int pageNumber, int pageSize, string? searchTerm, InputCampaignStatus? status, InputCampaignMode? mode, CancellationToken ct);
    Task<Result<CampaignDetailResponse>> GetCampaignAsync(Guid id, CancellationToken ct);
    Task<Result<PaginatedList<CampaignItemResponse>>> GetItemsAsync(Guid campaignId, int pageNumber, int pageSize, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandResponse>>> GetMyDemandsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandResponse>>> GetDemandsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct);
    Task<Result<PaginatedList<CampaignItemBalanceResponse>>> GetSummaryAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandResponse>>> GetAllocationsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct);
    Task<Result<PaginatedList<SupplierDeliveryResponse>>> GetDeliveriesAsync(Guid campaignId, int pageNumber, int pageSize, CancellationToken ct);
    Task<Result<SupplierDeliveryResponse>> GetDeliveryAsync(Guid campaignId, Guid id, CancellationToken ct);
    Task<Result<PaginatedList<SupplierDeliveryLineResponse>>> GetDeliveryLinesAsync(Guid campaignId, Guid id, int pageNumber, int pageSize, CancellationToken ct);
    Task<Result<PaginatedList<InputHandoverResponse>>> GetHandoversAsync(int pageNumber, int pageSize, Guid? campaignId, Guid? targetOrchardId, HandoverStatus? handoverStatus, CancellationToken ct);
    Task<Result<InputHandoverResponse>> GetHandoverAsync(Guid id, CancellationToken ct);
    Task<Result<PaginatedList<InputHandoverLineResponse>>> GetHandoverLinesAsync(Guid id, int pageNumber, int pageSize, CancellationToken ct);
    Task<Result<CampaignExportResponse>> ExportDemandSummaryAsync(Guid campaignId, CancellationToken ct);
}
