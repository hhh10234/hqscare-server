using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination;

public interface IInputCoordinationQueries
{
    Task<Result<PaginatedList<CampaignSummaryDto>>> GetCampaignsAsync(InputCoordinationPage page, CancellationToken ct);
    Task<Result<CampaignDetailDto>> GetCampaignAsync(Guid id, CancellationToken ct);
    Task<Result<PaginatedList<CampaignItemDto>>> GetItemsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandDto>>> GetMyDemandsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandDto>>> GetDemandsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<CampaignItemBalanceDto>>> GetSummaryAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<InputDemandDto>>> GetAllocationsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<SupplierDeliveryDto>>> GetDeliveriesAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct);
    Task<Result<SupplierDeliveryDto>> GetDeliveryAsync(Guid campaignId, Guid id, CancellationToken ct);
    Task<Result<PaginatedList<SupplierDeliveryLineDto>>> GetDeliveryLinesAsync(Guid campaignId, Guid id, InputCoordinationPage page, CancellationToken ct);
    Task<Result<PaginatedList<InputHandoverDto>>> GetHandoversAsync(InputCoordinationPage page, CancellationToken ct);
    Task<Result<InputHandoverDto>> GetHandoverAsync(Guid id, CancellationToken ct);
    Task<Result<PaginatedList<InputHandoverLineDto>>> GetHandoverLinesAsync(Guid id, InputCoordinationPage page, CancellationToken ct);
}
