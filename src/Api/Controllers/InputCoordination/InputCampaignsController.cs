using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaign;
using HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;
using HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;
using HQSCare.Application.Features.InputCoordination.Queries.ExportCampaignDemandSummary;
using HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;
using HQSCare.Application.Features.InputCoordination.Commands.ChangeInputCampaign;
using HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;
using HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputPurchase;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/input-campaigns")]
public sealed class InputCampaignsController : ApiControllerBase
{
    [HttpGet("{campaignId:guid}/demand-summary/export", Name = "InputCampaigns_ExportDemandSummary")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(byte[]), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportDemandSummaryAsync([FromRoute] Guid campaignId, CancellationToken ct)
    {
        var result = await Sender.Send(new ExportCampaignDemandSummaryQuery(campaignId), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }
        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet(Name = "InputCampaigns_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<CampaignSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? searchTerm = null,
        [FromQuery] InputCampaignStatus? status = null,
        [FromQuery] InputCampaignMode? mode = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetInputCampaignsQuery(pageNumber, pageSize, searchTerm, status, mode), ct));
    }

    [HttpGet("{id:guid}", Name = "InputCampaigns_GetById")]
    [ProducesResponseType(typeof(CampaignDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetInputCampaignQuery(id), ct));
    }

    [HttpGet("{campaignId:guid}/items", Name = "InputCampaigns_GetItemsPaged")]
    [ProducesResponseType(typeof(PaginatedList<CampaignItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetItemsPagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetCampaignItemsQuery(campaignId, pageNumber, pageSize), ct));
    }

    [HttpGet("{campaignId:guid}/demand-summary", Name = "InputCampaigns_GetDemandSummaryPaged")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(PaginatedList<CampaignItemBalanceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDemandSummaryPagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? campaignItemId = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetCampaignDemandSummaryQuery(campaignId, pageNumber, pageSize, campaignItemId), ct));
    }

    [HttpPost(Name = "InputCampaigns_Create")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CoordinationResourceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync([FromBody] CreateCampaignInput body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateInputCampaignCommand(body), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return HandleCreatedResult(result, $"/api/input-campaigns/{result.Value.Id}");
    }

    [HttpPut("{campaignId:guid}/draft", Name = "InputCampaigns_UpdateDraft")]
    [ActionName("UpdateDraft")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateDraftAsync(Guid campaignId, [FromBody] UpdateInputCampaignDraftRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeInputCampaignCommand(campaignId, body.ExpectedVersion, CampaignChange.UpdateDraft, Campaign: body.Campaign), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpDelete("{campaignId:guid}/draft", Name = "InputCampaigns_DeleteDraft")]
    [ActionName("DeleteDraft")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> DeleteDraftAsync(Guid campaignId, [FromBody] CampaignVersionInput body, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeInputCampaignCommand(campaignId, body.ExpectedVersion, CampaignChange.DeleteDraft), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost("{campaignId:guid}/close-registration", Name = "InputCampaigns_CloseRegistration")]
    [ActionName("CloseRegistration")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CloseRegistrationAsync(Guid campaignId, [FromBody] ChangeInputCampaignStatusRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeInputCampaignCommand(campaignId, body.ExpectedVersion, CampaignChange.CloseRegistration, body.Reason), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost("{campaignId:guid}/cancel", Name = "InputCampaigns_Cancel")]
    [ActionName("Cancel")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CancelAsync(Guid campaignId, [FromBody] ChangeInputCampaignStatusRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeInputCampaignCommand(campaignId, body.ExpectedVersion, CampaignChange.Cancel, body.Reason), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost("{campaignId:guid}/publish", Name = "InputCampaigns_Publish")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> PublishAsync([FromRoute] Guid campaignId, [FromBody] CampaignVersionInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new PublishInputCampaignCommand(campaignId, body), ct));
    }

    [HttpPost("{campaignId:guid}/confirm-purchase", Name = "InputCampaigns_ConfirmPurchase")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ConfirmPurchaseAsync([FromRoute] Guid campaignId, [FromBody] ConfirmPurchaseInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new ConfirmInputPurchaseCommand(campaignId, body), ct));
    }

}
