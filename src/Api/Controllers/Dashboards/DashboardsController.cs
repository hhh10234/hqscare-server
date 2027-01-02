using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationDashboard;
using HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalDashboard;
using HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetRecordDetail;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize]
public sealed class DashboardsController : ApiControllerBase
{
    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("orchard-operational")]
    [ProducesResponseType(typeof(OrchardOperationalDashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardOperationalDashboardAsync(
        [FromQuery] int boundedLimit = 5,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetOrchardOperationalDashboardQuery(boundedLimit, orchardId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("orchard-operational/indicators/{indicator}")]
    [ProducesResponseType(typeof(PaginatedList<OrchardIndicatorItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardOperationalIndicatorAsync(
        [FromRoute] string indicator,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetOrchardOperationalIndicatorQuery(indicator, pageNumber, pageSize, orchardId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("cooperative-coordination")]
    [ProducesResponseType(typeof(CooperativeCoordinationDashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCooperativeCoordinationDashboardAsync(
        [FromQuery] int boundedLimit = 5,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCooperativeCoordinationDashboardQuery(boundedLimit);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("cooperative-coordination/indicators/{indicator}")]
    [ProducesResponseType(typeof(PaginatedList<CooperativeIndicatorItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCooperativeCoordinationIndicatorAsync(
        [FromRoute] string indicator,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCooperativeCoordinationIndicatorQuery(indicator, pageNumber, pageSize);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("records/{recordType}/{recordId:guid}")]
    [ProducesResponseType(typeof(SafeRecordDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRecordDetailAsync(
        [FromRoute] string recordType,
        [FromRoute] Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetRecordDetailQuery(recordType, recordId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }
}
