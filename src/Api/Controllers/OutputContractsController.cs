using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class OutputContractsController : ApiControllerBase
{
    [HttpPost("/api/output-contracts")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(CreateOutputContractCommand command, CancellationToken ct)
    {
        var result = await Sender.Send(command, ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/output-contracts/{result.Value.Id}" : null);
    }

    [HttpGet("/api/output-contracts/{id:guid}")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetOutputContractQuery(id), ct));

}
