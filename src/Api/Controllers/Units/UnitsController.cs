using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.Commands.CreateUnit;
using HQSCare.Application.Features.Units.Commands.CreateUnitByName;
using HQSCare.Application.Features.Units.Commands.UpdateUnit;
using HQSCare.Application.Features.Units.Commands.UpdateUnitStatus;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Application.Features.Units.Queries.GetUnitById;
using HQSCare.Application.Features.Units.Queries.GetUnitNameOptions;
using HQSCare.Application.Features.Units.Queries.GetUnitsPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class UnitsController : ApiControllerBase
{
    [HttpPut("~/api/units/{id:guid}/status")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateStatusAsync(
        [FromRoute] Guid id, [FromBody] UpdateUnitStatusRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateUnitStatusCommand(id, request.IsActive, request.RowVersion), cancellationToken));
    }

    [HttpGet("~/api/units")]
    [ProducesResponseType(typeof(PaginatedList<UnitResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetUnitsPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/units/{id:guid}")]
    [ProducesResponseType(typeof(UnitResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetUnitByIdQuery(id), cancellationToken));
    }

    [HttpPost("~/api/units")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateUnitResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateUnitRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CreateUnitCommand(request.Code, request.Name, request.Description,
            request.InputProductLinks), cancellationToken);
        var location = result.IsSuccess ? $"/api/units/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("~/api/units/name-options")]
    [ProducesResponseType<PaginatedList<UnitNameOptionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetNameOptionsAsync(
        [FromQuery] GetUnitNameOptionsQuery query, CancellationToken cancellationToken) =>
        HandleResult(await Sender.Send(query, cancellationToken));

    [HttpPost("~/api/units/by-name")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType<CreateUnitResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateByNameAsync(
        [FromBody] CreateUnitByNameRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CreateUnitByNameCommand(request.Name, request.Description,
            request.InputProductLinks), cancellationToken);
        var location = result.IsSuccess ? $"/api/units/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("~/api/units/{id:guid}")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id, [FromBody] UpdateUnitRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateUnitCommand(id, request.Name, request.Description, request.RowVersion, request.InputProductLinks),
            cancellationToken));
    }
}
