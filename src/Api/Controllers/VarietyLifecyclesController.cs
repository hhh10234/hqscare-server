using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/variety-lifecycles")]
public sealed class VarietyLifecyclesController : ApiControllerBase
{
    [HttpPost(Name = "VarietyLifecycles_Create")]
    [ActionName("Create")]
    [ProducesResponseType(typeof(CreateVarietyLifecycleResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateVarietyLifecycleCommand command,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(command, cancellationToken);
        var location = result.IsSuccess ? $"/api/variety-lifecycles/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{id:guid}", Name = "VarietyLifecycles_Update")]
    [ActionName("Update")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateVarietyLifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateVarietyLifecycleCommand(
            id,
            request.EffectiveDate,
            request.RowVersion,
            request.Reason,
            request.Stages);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}", Name = "VarietyLifecycles_GetById")]
    [ActionName("GetById")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVarietyLifecycleDetailQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("current", Name = "VarietyLifecycles_GetCurrentByVariety")]
    [ActionName("GetCurrentByVariety")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentByVarietyAsync(
        [FromQuery] Guid varietyId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVarietyLifecycleByVarietyQuery(varietyId), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet(Name = "VarietyLifecycles_GetPaged")]
    [ActionName("GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<VarietyLifecycleSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] Guid? varietyId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetVarietyLifecyclesPagedQuery(varietyId, pageNumber, pageSize);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}/versions", Name = "VarietyLifecycles_GetVersions")]
    [ActionName("GetVersions")]
    [ProducesResponseType(typeof(IReadOnlyList<VarietyLifecycleVersionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVersionsAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVarietyLifecycleVersionsQuery(id), cancellationToken);
        return HandleResult(result);
    }
}
