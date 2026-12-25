using HQSCare.Application.Features.HarvestGrades.Queries.GetGradeSuggestions;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// AMENDMENT-v0.7 F1 (a): grade names suggested on contract forms; names only, merged across orchards.
[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class GradeSuggestionsController : ApiControllerBase
{
    [HttpGet("/api/grade-suggestions", Name = "GradeSuggestions_Get")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync([FromQuery] Guid varietyId, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetGradeSuggestionsQuery(varietyId), ct));
}
