using HQSCare.Api.RateLimiting;
using HQSCare.Application.Features.Account.Commands.ChangePassword;
using HQSCare.Application.Features.Account.Commands.ConfirmEmailVerification;
using HQSCare.Application.Features.Account.Commands.ConfirmRecoveryEmailChange;
using HQSCare.Application.Features.Account.Commands.RequestEmailVerification;
using HQSCare.Application.Features.Account.Commands.RequestRecoveryEmailChange;
using HQSCare.Application.Features.Account.Commands.UpdateProfile;
using HQSCare.Application.Features.Account.Contracts;
using HQSCare.Application.Features.Account.Queries.GetMyProfile;
using HQSCare.Application.Features.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HQSCare.Api.Controllers;

[Authorize]
public sealed class AccountController : ApiControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMyProfileAsync(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMyProfileQuery(), cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("me")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProfileAsync(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new UpdateProfileCommand(request.FullName, request.PhoneNumber, request.RowVersion),
            cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("recovery-email/request")]
    [EnableRateLimiting(RateLimitPolicyNames.RecoveryEmailRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestRecoveryEmailChangeAsync(
        [FromBody] RequestRecoveryEmailChangeRequest request, CancellationToken cancellationToken)
        => HandleResult(await Sender.Send(
            new RequestRecoveryEmailChangeCommand(request.Email, request.RowVersion),
            cancellationToken));

    [HttpPost("recovery-email/confirm")]
    [EnableRateLimiting(RateLimitPolicyNames.RecoveryEmailConfirm)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmRecoveryEmailChangeAsync(
        [FromBody] ConfirmRecoveryEmailChangeRequest request, CancellationToken cancellationToken)
        => HandleResult(await Sender.Send(
            new ConfirmRecoveryEmailChangeCommand(request.Email, request.Code, request.RowVersion),
            cancellationToken));

    [HttpPost("email-verification/request")]
    [EnableRateLimiting(RateLimitPolicyNames.RecoveryEmailRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestEmailVerificationAsync(
        [FromBody] RequestEmailVerificationRequest request, CancellationToken cancellationToken)
        => HandleResult(await Sender.Send(
            new RequestEmailVerificationCommand(request.RowVersion),
            cancellationToken));

    [HttpPost("email-verification/confirm")]
    [EnableRateLimiting(RateLimitPolicyNames.RecoveryEmailConfirm)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmEmailVerificationAsync(
        [FromBody] ConfirmEmailVerificationRequest request, CancellationToken cancellationToken)
        => HandleResult(await Sender.Send(
            new ConfirmEmailVerificationCommand(request.Code, request.RowVersion),
            cancellationToken));

    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangePasswordAsync(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ChangePasswordCommand(request.CurrentPassword, request.NewPassword),
            cancellationToken);
        return HandleResult(result);
    }
}
