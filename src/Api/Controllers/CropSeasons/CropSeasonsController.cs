using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;
using HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;
using HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;
using HQSCare.Application.Features.CropSeasons.Commands.CancelCropSeason;
using HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Commands.RenameCropSeason;
using HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;
using HQSCare.Application.Features.CropSeasons.Commands.SetExpectedYield;
using HQSCare.Application.Features.CropSeasons.Commands.UpdateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;
using HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonDetail;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;
using HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;
using HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize]
[Route("api/crop-seasons")]
public sealed class CropSeasonsController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost(Name = "CropSeasons_Create")]
    [ActionName("Create")]
    [ProducesResponseType(typeof(CreateCropSeasonResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateCropSeasonRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateCropSeasonCommand(
                request.MemberOrchardId,
                request.ZoneId,
                request.VarietyId,
                request.CurrentLifecycleStageId,
                request.BaselineLifecycleId,
                request.InitialSeasonalStageId,
                request.SeasonName,
                request.StartDate,
                request.EndDate, request.OneTimeDates, request.ExpectedReviewDates, request.ExpectedYieldKg,
                request.ExpectedHarvestFrom, request.ExpectedHarvestTo, request.RequestId, request.RecipientId),
            cancellationToken);
        var location = result.IsSuccess ? $"/api/crop-seasons/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPatch("{id:guid}", Name = "CropSeasons_Rename")]
    [ActionName("Rename")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RenameAsync(
        Guid id,
        [FromBody] RenameCropSeasonRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new RenameCropSeasonCommand(id, request.SeasonName, request.RowVersion), cancellationToken);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPut("{id:guid}", Name = "CropSeasons_Update")]
    [ActionName("Update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(Guid id, [FromBody] UpdateCropSeasonRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new UpdateCropSeasonCommand(id, request), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    // FE-02 AMENDMENT-v0.9 §6 (GBR-153).
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPut("{id:guid}/expected-yield", Name = "CropSeasons_SetExpectedYield")]
    [ActionName("SetExpectedYield")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> SetExpectedYieldAsync(Guid id, [FromBody] SetExpectedYieldRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new SetExpectedYieldCommand(id, request.ExpectedYieldKg, request.HarvestFrom, request.HarvestTo,
            request.RowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{id:guid}/close", Name = "CropSeasons_Close")]
    [ActionName("Close")]
    [ProducesResponseType(typeof(CloseCropSeasonResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CloseAsync(Guid id, [FromBody] CloseCropSeasonRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new CloseCropSeasonCommand(id, request.EndDate, request.RowVersion), ct);
        return result.IsSuccess ? Ok(new CloseCropSeasonResponse(result.Value)) : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{id:guid}/cancel", Name = "CropSeasons_Cancel")]
    [ActionName("Cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CancelAsync(Guid id, [FromBody] CancelCropSeasonRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new CancelCropSeasonCommand(id, request.Reason, request.RowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{id:guid}/care-plan", Name = "CropSeasons_ApplyCarePlan")]
    [ActionName("ApplyCarePlan")]
    [ProducesResponseType(typeof(ApplySeasonalCarePlanResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ApplyCarePlanAsync(
        [FromRoute] Guid id,
        [FromBody] ApplySeasonalCarePlanRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ApplySeasonalCarePlanCommand(
            id,
            request.RowVersion,
            request.OneTimeDates,
            request.ExpectedReviewDates);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{id}/stages/{stageId}/reviews", Name = "CropSeasons_ReviewStage")]
    [ActionName("ReviewStage")]
    [ProducesResponseType(typeof(ReviewStageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ReviewStageAsync(
        [FromRoute] Guid id,
        [FromRoute] Guid stageId,
        [FromBody] ReviewStageRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReviewCropSeasonStageCommand(
            id,
            stageId,
            request.ReviewDate,
            request.FieldObservations,
            request.Decision,
            request.Reason,
            request.NextReviewDate,
            request.NextStageOneTimeDates,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{id:guid}/care-plan/adjustments", Name = "CropSeasons_AdjustCarePlan")]
    [ActionName("AdjustCarePlan")]
    [ProducesResponseType(typeof(AdjustCarePlanResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> AdjustCarePlanAsync(
        [FromRoute] Guid id,
        [FromBody] AdjustCarePlanRequest request,
        CancellationToken cancellationToken)
    {
        var command = new AdjustCarePlanCommand(
            id,
            request.CareActionId ?? Guid.Empty,
            request.AdjustedRule,
            request.Reason,
            request.EffectiveDate,
            request.NewCycleIntervalDays,
            request.NewOneTimeDate,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet("{id:guid}/care-plan", Name = "CropSeasons_GetSeasonalCarePlan")]
    [ActionName("GetSeasonalCarePlan")]
    [ProducesResponseType(typeof(SeasonalCarePlanDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetSeasonalCarePlanAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSeasonalCarePlanQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet("{id:guid}/care-plan/adjustments", Name = "CropSeasons_GetCarePlanAdjustments")]
    [ActionName("GetCarePlanAdjustments")]
    [ProducesResponseType(typeof(PagedAdjustmentsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCarePlanAdjustmentsAsync(
        [FromRoute] Guid id,
        [FromQuery] int limit = 20,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetAdjustmentsHistoryQuery(id, limit, cursor), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet("{id:guid}", Name = "CropSeasons_GetById")]
    [ActionName("GetById")]
    [ProducesResponseType(typeof(CropSeasonDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCropSeasonDetailQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet(Name = "CropSeasons_GetPaged")]
    [ActionName("GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<CropSeasonSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] Guid? memberOrchardId,
        [FromQuery] Guid? zoneId,
        [FromQuery] Guid? varietyId,
        [FromQuery] string? status,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCropSeasonsPagedQuery(
            memberOrchardId,
            zoneId,
            varietyId,
            status,
            pageNumber,
            pageSize);

        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("/api/zones/{zoneId:guid}/crop-seasons/compare")]
    [ProducesResponseType(typeof(CropSeasonComparisonResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CompareCropSeasonsAsync(
        [FromRoute] Guid zoneId,
        [FromQuery] List<Guid> seasonIds,
        CancellationToken cancellationToken = default)
    {
        var query = new CompareCropSeasonsQuery(zoneId, seasonIds);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("{cropSeasonId:guid}/production-summary/preview")]
    [ProducesResponseType(typeof(SeasonProductionSummaryPreviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetSeasonProductionSummaryPreviewAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetSeasonProductionSummaryPreviewQuery(cropSeasonId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("{cropSeasonId:guid}/production-summary/publish")]
    [ProducesResponseType(typeof(SeasonProductionSummaryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PublishSeasonProductionSummaryAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var command = new PublishSeasonProductionSummaryCommand(cropSeasonId);
        var result = await Sender.Send(command, cancellationToken);
        return HandleCreatedResult(result, $"/api/crop-seasons/{cropSeasonId}/production-summary");
    }

    [HttpGet("{cropSeasonId:guid}/production-summary")]
    [ProducesResponseType(typeof(SeasonProductionSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublishedSeasonProductionSummaryAsync(
        [FromRoute] Guid cropSeasonId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPublishedSeasonProductionSummaryQuery(cropSeasonId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet("{cropSeasonId}/care-schedule", Name = "CropSeasons_GetCareSchedule")]
    [ProducesResponseType(typeof(CareScheduleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCareScheduleAsync(
        [FromRoute] Guid cropSeasonId,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] Guid? stageId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] string? careType = null,
        [FromQuery] string? status = null,
        [FromQuery] string? operationalState = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: null,
            CropSeasonId: cropSeasonId,
            ZoneId: zoneId,
            StageId: stageId,
            FromDate: fromDate,
            ToDate: toDate,
            CareType: careType,
            Status: status,
            OperationalState: operationalState,
            PageNumber: pageNumber,
            PageSize: pageSize);

        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("technical-options", Name = "CropSeasons_TechnicalOptions")]
    [ActionName("TechnicalOptions")]
    [ProducesResponseType(typeof(TechnicalOptions), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> TechnicalOptionsAsync([FromQuery] Guid? orchardId, CancellationToken ct)
        => HandleResult(await Sender.Send(new TechnicalOptionsQuery(orchardId), ct));
}
