using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductCategories;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Orchard Owners read the shared catalog to map their inventory items (UC-068); only the Cooperative Representative
// maintains it (UC-067, SPEC feat-master-data-orchards §2).
[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
public sealed class InputProductsController : ApiControllerBase
{
    [HttpGet("~/api/input-products")]
    [ProducesResponseType(typeof(PaginatedList<InputProductResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] GetInputProductsPagedQuery query, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    /// <summary>Distinct category names used by active and inactive products in the shared catalog.</summary>
    [HttpGet("~/api/input-products/categories")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCategoriesAsync(CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetInputProductCategoriesQuery(), cancellationToken));
    }

    [HttpGet("~/api/input-products/{id:guid}")]
    [ProducesResponseType(typeof(InputProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new GetInputProductByIdQuery(id), cancellationToken));
    }

    [HttpPost("~/api/input-products")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CreateInputProductResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateInputProductRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new CreateInputProductCommand(
                request.ProductName,
                request.Category,
                request.PurchasePackage,
                request.Brand,
                request.Manufacturer,
                request.ActiveIngredient,
                request.RegistrationCode,
                request.VietGapPermittedStatus,
                request.PreHarvestIntervalDays,
                request.ReEntryIntervalHours,
                request.UsageRestrictionNote,
                request.UnitLinks),
            cancellationToken);
        var location = result.IsSuccess ? $"/api/input-products/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("~/api/input-products/{id:guid}")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id, [FromBody] UpdateInputProductRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateInputProductCommand(
                id,
                request.ProductName,
                request.Category,
                request.PurchasePackage,
                request.Brand,
                request.Manufacturer,
                request.ActiveIngredient,
                request.RowVersion,
                request.RegistrationCode,
                request.VietGapPermittedStatus,
                request.PreHarvestIntervalDays,
                request.ReEntryIntervalHours,
                request.UsageRestrictionNote,
                request.UnitLinks),
            cancellationToken));
    }

    [HttpPut("~/api/input-products/{id:guid}/status")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateStatusAsync(
        [FromRoute] Guid id, [FromBody] UpdateInputProductStatusRequest request, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(
            new UpdateInputProductStatusCommand(id, request.IsActive, request.RowVersion), cancellationToken));
    }

    [HttpDelete("~/api/input-products/{id:guid}")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(
        [FromRoute] Guid id, [FromQuery] string rowVersion, CancellationToken cancellationToken)
    {
        return HandleResult(await Sender.Send(new DeleteInputProductCommand(id, rowVersion), cancellationToken));
    }
}
