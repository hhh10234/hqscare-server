using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;
using HQSCare.Application.Features.Varieties.Commands.UpdateVariety;
using HQSCare.Application.Features.Varieties.Commands.UpdateVarietyStatus;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.Varieties.Queries.GetVarietyById;
using HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;
using HQSCare.Application.Features.Varieties.Queries.GetVarietiesPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class VarietiesController : ApiControllerBase
{
    [HttpPut("~/api/varieties/{id:guid}/status")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateStatusAsync(
        [FromRoute] Guid id, [FromBody] UpdateVarietyStatusRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateVarietyStatusCommand(id, request.IsActive, request.RowVersion), cancellationToken));
    }

    [HttpGet("~/api/varieties")]
    [ProducesResponseType(typeof(PaginatedList<VarietyResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetVarietiesPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/varieties/{id:guid}")]
    [ProducesResponseType(typeof(VarietyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetVarietyByIdQuery(id), cancellationToken));
    }

    [HttpPost("~/api/varieties")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateVarietyResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateVarietyRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateVarietyCommand(request.FruitTypeId, request.Name, request.Description),
            cancellationToken);
        var location = result.IsSuccess ? $"/api/varieties/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("~/api/varieties/by-name")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateVarietyResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateByNameAsync(
        [FromBody] CreateVarietyByNameRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateVarietyByNameCommand(request.FruitTypeId, request.Name, request.Description),
            cancellationToken);
        var location = result.IsSuccess ? $"/api/varieties/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("~/api/varieties/name-options")]
    [ProducesResponseType(typeof(PaginatedList<VarietyNameOptionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetNameOptionsAsync(
        [FromQuery] GetVarietyNameOptionsQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpPut("~/api/varieties/{id:guid}")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id, [FromBody] UpdateVarietyRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateVarietyCommand(id, request.Name, request.Description, request.RowVersion),
            cancellationToken));
    }
}
