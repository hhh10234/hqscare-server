using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/input-products")]
public sealed class InputProductsController : ApiControllerBase
{
    [HttpGet(Name = "InputProducts_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<InputProductDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetInputProductsPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("{id:guid}", Name = "InputProducts_GetById")]
    [ProducesResponseType(typeof(InputProductDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetInputProductByIdQuery(id), cancellationToken));
    }
}
