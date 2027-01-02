using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetOrchardProtocolComplianceDetail;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolDeviationDetail;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
[Route("api/reports")]
public sealed class ReportsController : ApiControllerBase
{
    /// <summary>Gets one minor or major protocol deviation by its exact adjustment identifier.</summary>
    /// <remarks>Read-only technical data, independent of report filters. Does not grant exception review or private season access.</remarks>
    [HttpGet("protocol-compliance/deviations/{adjustmentId:guid}", Name = "Reports_GetProtocolDeviationDetail")]
    [ActionName("GetProtocolDeviationDetail")]
    [ProducesResponseType(typeof(ProtocolDeviationSummaryItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProtocolDeviationDetailAsync(
        [FromRoute] Guid adjustmentId,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetProtocolDeviationDetailQuery(adjustmentId), cancellationToken);
        return HandleResult(result);
    }

    /// <summary>Gets protocol compliance for a Vietnam calendar period, inclusive of both dates.</summary>
    /// <remarks>The KPI defaults to the last 30 days through today. Lookahead controls upcoming work.</remarks>
    [HttpGet("protocol-compliance", Name = "Reports_GetProtocolCompliance")]
    [ActionName("GetProtocolCompliance")]
    [ProducesResponseType(typeof(ProtocolComplianceReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetProtocolComplianceAsync(
        [FromQuery] Guid? varietyId = null,
        [FromQuery] Guid? memberOrchardId = null,
        [FromQuery] CropSeasonStatus? seasonStatus = null,
        [FromQuery] int lookaheadDays = 7,
        [FromQuery] DateOnly? periodStart = null,
        [FromQuery] DateOnly? periodEnd = null,
        [FromQuery] Guid? varietyLifecycleId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetProtocolComplianceReportQuery(varietyId, memberOrchardId, seasonStatus, lookaheadDays, periodStart, periodEnd, varietyLifecycleId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>Gets an orchard's due mandatory occurrences for the selected Vietnam calendar period.</summary>
    /// <remarks>The KPI defaults to the last 30 days through today. Lookahead controls upcoming work.</remarks>
    [HttpGet("protocol-compliance/orchards/{orchardId:guid}", Name = "Reports_GetOrchardProtocolComplianceDetail")]
    [ActionName("GetOrchardProtocolComplianceDetail")]
    [ProducesResponseType(typeof(OrchardProtocolComplianceDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardProtocolComplianceDetailAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] Guid? varietyId = null,
        [FromQuery] CropSeasonStatus? seasonStatus = null,
        [FromQuery] int lookaheadDays = 7,
        [FromQuery] DateOnly? periodStart = null,
        [FromQuery] DateOnly? periodEnd = null,
        [FromQuery] Guid? varietyLifecycleId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetOrchardProtocolComplianceDetailQuery(orchardId, seasonStatus, lookaheadDays, periodStart, periodEnd, varietyId, varietyLifecycleId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }
}
