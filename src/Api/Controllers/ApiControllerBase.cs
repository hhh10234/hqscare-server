using HQSCare.Api.Extensions;
using HQSCare.Domain.Common;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public abstract class ApiControllerBase : ControllerBase
{
    private ISender? _sender;

    protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    protected IActionResult HandleResult(Result result) => result.ToActionResult(HttpContext);

    protected IActionResult HandleAcceptedResult(Result result) => result.ToAcceptedResult(HttpContext);

    protected IActionResult HandleResult<T>(Result<T> result) => result.ToActionResult(HttpContext);

    protected IActionResult HandleCreatedResult<T>(Result<T> result, string? uri = null) =>
        result.ToCreatedResult(uri, HttpContext);
}
