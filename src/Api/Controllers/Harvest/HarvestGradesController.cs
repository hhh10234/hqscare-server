using HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrades;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Harvest grades are private to the orchard owner (UC-078, GBR-04): the role gate admits only Orchard Owners, and every
// handler also checks that the orchard belongs to the caller, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/varieties/{varietyId:guid}/harvest-grades")]
public sealed class HarvestGradesController : ApiControllerBase
{
    [HttpGet(Name = "HarvestGrades_GetList")]
    [ProducesResponseType(typeof(IReadOnlyList<HarvestGradeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromQuery] HarvestGradeStatus? status = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetHarvestGradesQuery(orchardId, varietyId, status), ct));
    }

    [HttpGet("{gradeId:guid}", Name = "HarvestGrades_GetById")]
    [ProducesResponseType(typeof(HarvestGradeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromRoute] Guid gradeId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetHarvestGradeQuery(orchardId, varietyId, gradeId), ct));
    }

    [HttpPost(Name = "HarvestGrades_Create")]
    [ProducesResponseType(typeof(CreateHarvestGradeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromBody] CreateHarvestGradeRequest request,
        CancellationToken ct)
    {
        var command = new CreateHarvestGradeCommand(
            orchardId, varietyId, request.GradeName, request.GradeOrder, request.Description);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{gradeId:guid}", Name = "HarvestGrades_Update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromRoute] Guid gradeId,
        [FromBody] UpdateHarvestGradeRequest request,
        CancellationToken ct)
    {
        var command = new UpdateHarvestGradeCommand(
            orchardId, varietyId, gradeId, request.GradeName, request.GradeOrder, request.Description, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpPost("{gradeId:guid}/retire", Name = "HarvestGrades_Retire")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RetireAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromRoute] Guid gradeId,
        [FromBody] RetireHarvestGradeRequest request,
        CancellationToken ct)
    {
        var command = new RetireHarvestGradeCommand(orchardId, varietyId, gradeId, request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    [HttpDelete("{gradeId:guid}", Name = "HarvestGrades_Delete")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid varietyId,
        [FromRoute] Guid gradeId,
        [FromQuery] string? rowVersion,
        CancellationToken ct)
    {
        var command = new DeleteHarvestGradeCommand(orchardId, varietyId, gradeId, rowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }
}
