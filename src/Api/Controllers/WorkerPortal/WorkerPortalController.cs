using HQSCare.Api.Extensions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Common;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

/// <summary>
/// Anonymous-capable Worker Portal endpoints (W1-W19) protected by dedicated Worker JWT schemes,
/// strict 16 KiB JSON guards, C2 distributed rate limits, and SQL security authority checks.
/// </summary>
[Route("api/worker-portal")]
[Authorize(AuthenticationSchemes = AllWorkerSchemes)]
public sealed partial class WorkerPortalController(
    IWorkerPortalRateLimiter rateLimiter,
    ICurrentUser currentUser) : ApiControllerBase
{
    private const string AllWorkerSchemes =
        $"{WorkerPortalSchemes.WorkerJoin},{WorkerPortalSchemes.WorkerRecovery},{WorkerPortalSchemes.WorkerTask}";

    private void ApplySecurityHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    private Task<IActionResult?> EnforceWorkerRateLimitAsync(
        Guid routeTaskId,
        bool isMutation,
        CancellationToken ct)
        => EnforceWorkerRateLimitAsync(
            routeTaskId,
            isMutation ? WorkerRateLimitBucket.ProgressOrComplete : WorkerRateLimitBucket.Read,
            ct);

    private async Task<IActionResult?> EnforceWorkerRateLimitAsync(
        Guid routeTaskId,
        WorkerRateLimitBucket bucket,
        CancellationToken ct)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor
            || workerActor.TaskId != routeTaskId)
        {
            return null;
        }

        Result rateResult = bucket switch
        {
            WorkerRateLimitBucket.ProgressOrComplete => await rateLimiter.CheckAndConsumeWorkerProgressOrCompleteAsync(workerActor.SessionId, workerActor.TaskId, ct),
            WorkerRateLimitBucket.PhotoUploadStart => await rateLimiter.CheckAndConsumeWorkerPhotoUploadStartAsync(workerActor.SessionId, workerActor.TaskId, ct),
            WorkerRateLimitBucket.PhotoDownloadStart => await rateLimiter.CheckAndConsumeWorkerPhotoDownloadStartAsync(workerActor.SessionId, workerActor.TaskId, ct),
            _ => await rateLimiter.CheckAndConsumeWorkerReadAsync(workerActor.SessionId, workerActor.TaskId, ct),
        };

        return rateResult.IsFailure
            ? ResultExtensions.CreateProblemResult(rateResult.Error, HttpContext)
            : null;
    }

    private enum WorkerRateLimitBucket
    {
        Read = 0,
        ProgressOrComplete = 1,
        PhotoUploadStart = 2,
        PhotoDownloadStart = 3
    }
}
