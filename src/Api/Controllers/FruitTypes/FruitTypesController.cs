using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeNameOptions;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypesPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class FruitTypesController : ApiControllerBase
{
    [HttpPut("~/api/fruit-types/{id:guid}/status")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateStatusAsync(
        [FromRoute] Guid id, [FromBody] UpdateFruitTypeStatusRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateFruitTypeStatusCommand(id, request.IsActive, request.RowVersion), cancellationToken));
    }

    [HttpGet("~/api/fruit-types")]
    [ProducesResponseType(typeof(PaginatedList<FruitTypeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetFruitTypesPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("~/api/fruit-types/{id:guid}")]
    [ProducesResponseType(typeof(FruitTypeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetFruitTypeByIdQuery(id), cancellationToken));
    }

    [HttpPost("~/api/fruit-types")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateFruitTypeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateFruitTypeRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CreateFruitTypeCommand(request.Name, request.Description), cancellationToken);
        var location = result.IsSuccess ? $"/api/fruit-types/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("~/api/fruit-types/by-name")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateFruitTypeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateByNameAsync(
        [FromBody] CreateFruitTypeByNameRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CreateFruitTypeByNameCommand(request.Name, request.Description), cancellationToken);
        var location = result.IsSuccess ? $"/api/fruit-types/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("~/api/fruit-types/name-options")]
    [ProducesResponseType(typeof(PaginatedList<FruitTypeNameOptionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetNameOptionsAsync(
        [FromQuery] GetFruitTypeNameOptionsQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpPut("~/api/fruit-types/{id:guid}")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id, [FromBody] UpdateFruitTypeRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateFruitTypeCommand(id, request.Name, request.Description, request.RowVersion),
            cancellationToken));
    }
}
