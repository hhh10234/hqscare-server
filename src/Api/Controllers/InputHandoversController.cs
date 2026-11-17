using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.Commands.CreateInputHandover;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputHandover;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;
using HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/input-handovers")]
public sealed class InputHandoversController : ApiControllerBase
{
    [HttpPost("~/api/input-campaigns/{campaignId:guid}/handovers", Name = "InputHandovers_Create")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CoordinationResourceDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync([FromRoute] Guid campaignId, [FromBody] CreateHandoverInput body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateInputHandoverCommand(campaignId, body), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return HandleCreatedResult(result, $"/api/input-handovers/{result.Value.Id}");
    }
    [HttpGet(Name = "InputHandovers_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<InputHandoverDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync([FromQuery] InputCoordinationPage page, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetInputHandoversQuery(page), ct));
    }

    [HttpGet("{id:guid}", Name = "InputHandovers_GetById")]
    [ProducesResponseType(typeof(InputHandoverDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetInputHandoverQuery(id), ct));
    }

    [HttpGet("{id:guid}/lines", Name = "InputHandovers_GetLinesPaged")]
    [ProducesResponseType(typeof(PaginatedList<InputHandoverLineDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLinesPagedAsync([FromRoute] Guid id, [FromQuery] InputCoordinationPage page, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetInputHandoverLinesQuery(id, page), ct));
    }

    [HttpPost("{id:guid}/confirm", Name = "InputHandovers_Confirm")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ConfirmAsync([FromRoute] Guid id, [FromBody] ConfirmHandoverInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new ConfirmInputHandoverCommand(id, body), ct));
    }
}
