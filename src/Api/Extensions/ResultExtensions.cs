using System.Globalization;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Mvc;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Api.Extensions;

public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result, HttpContext httpContext)
    {
        if (result.IsSuccess)
        {
            return new OkResult();
        }

        return CreateProblemResult(result.Error, httpContext);
    }

    public static IActionResult ToAcceptedResult(this Result result, HttpContext httpContext)
    {
        if (result.IsSuccess)
        {
            return new AcceptedResult();
        }

        return CreateProblemResult(result.Error, httpContext);
    }

    public static IActionResult ToActionResult<T>(this Result<T> result, HttpContext httpContext)
    {
        if (result.IsSuccess)
        {
            return new OkObjectResult(result.Value);
        }

        return CreateProblemResult(result.Error, httpContext);
    }

    public static IActionResult ToCreatedResult<T>(
        this Result<T> result,
        string? uri,
        HttpContext httpContext)
    {
        if (result.IsSuccess)
        {
            return new CreatedResult(uri ?? string.Empty, result.Value);
        }

        return CreateProblemResult(result.Error, httpContext);
    }

    internal static ObjectResult CreateProblemResult(Error error, HttpContext httpContext)
    {
        int status;
        if (error is WorkerPortalRateLimitRejectedError rateLimitError)
        {
            status = StatusCodes.Status429TooManyRequests;
            var retryAfter = Math.Max(1, rateLimitError.RetryAfterSeconds);
            httpContext.Response.Headers.RetryAfter =
                retryAfter.ToString(CultureInfo.InvariantCulture);
        }
        else if (error is StorageLogicalCapacityExceededError)
        {
            status = StatusCodes.Status507InsufficientStorage;
        }
        else if (string.Equals(error.Code, WorkerPortalErrors.CoordinationUnavailable.Code, StringComparison.Ordinal)
            || string.Equals(error.Code, WorkerPortalErrors.SecurityStateUnavailable.Code, StringComparison.Ordinal)
            || string.Equals(error.Code, WorkerPortalErrors.RateLimitUnavailable.Code, StringComparison.Ordinal))
        {
            status = StatusCodes.Status503ServiceUnavailable;
            httpContext.Response.Headers.RetryAfter = "5";
        }
        else if (string.Equals(error.Code, WorkerPortalErrors.CommitAmbiguous.Code, StringComparison.Ordinal)
            || string.Equals(error.Code, WorkerPortalErrors.ProjectionUnavailable.Code, StringComparison.Ordinal)
            || string.Equals(error.Code, CareScheduleErrors.ConsistentReadUnavailable.Code, StringComparison.Ordinal))
        {
            status = StatusCodes.Status503ServiceUnavailable;
        }
        else if (string.Equals(error.Code, "Common.TooManyRequests", StringComparison.Ordinal))
        {
            status = StatusCodes.Status429TooManyRequests;
            httpContext.Response.Headers.RetryAfter = "60";
        }
        else if (error.Type == ErrorType.Failure
            && string.Equals(error.Code, StorageErrors.DailyIngestionCeilingExceeded.Code, StringComparison.Ordinal))
        {
            status = StatusCodes.Status429TooManyRequests;
        }
        else if (error.Type == ErrorType.Failure
            && string.Equals(error.Code, CareTaskErrors.PhotoAttachment.LeaseExpired.Code, StringComparison.Ordinal))
        {
            status = StatusCodes.Status410Gone;
        }
        else if (error.Type == ErrorType.Failure
            && string.Equals(error.Code, CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, StringComparison.Ordinal))
        {
            status = StatusCodes.Status422UnprocessableEntity;
        }
        else if (error.Type == ErrorType.Failure && IsRetryableStorage503(error.Code))
        {
            status = StatusCodes.Status503ServiceUnavailable;
            httpContext.Response.Headers.RetryAfter = "5";
        }
        else
        {
            status = error.Type switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError,
            };
        }

        var path = httpContext.Request.Path.Value;
        if (!string.IsNullOrEmpty(path)
            && (path.StartsWith("/api/worker-portal", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/worker-invitation", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/worker-rejoin", StringComparison.OrdinalIgnoreCase)))
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.XContentTypeOptions = "nosniff";
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = error.Description,
            Detail = error.Description,
        };

        ProblemDetailsDefaults.Apply(problem, httpContext, error.Code);

        if (error is ValidationError validationError)
        {
            problem.Extensions["errors"] = validationError.Errors;
            problem.Extensions["validationErrors"] = validationError.ValidationErrors;
        }
        else if (error is OpenTasksNotConfirmedError openTasksError)
        {
            problem.Extensions["openTasks"] = openTasksError.OpenTasks;
            problem.Extensions["openTaskCount"] = openTasksError.OpenTaskCount;
            problem.Extensions["openTasksVersion"] = openTasksError.OpenTasksVersion;
        }
        else if (error is OccupiedPositionsConfirmationRequiredError confirmationRequiredError)
        {
            problem.Extensions["occupiedPositionIds"] = confirmationRequiredError.OccupiedPositionIds;
            problem.Extensions["occupiedCount"] = confirmationRequiredError.OccupiedCount;
            problem.Extensions["remainingEmptyCount"] = confirmationRequiredError.RemainingEmptyCount;
            problem.Extensions["confirmationSnapshotToken"] = confirmationRequiredError.ConfirmationSnapshotToken;
        }
        else if (error is PositionRequiresReplacementError replacementError)
        {
            problem.Extensions["requiresReplacementPositionIds"] = replacementError.RequiresReplacementPositionIds;
        }
        else if (error is AllPositionsOccupiedError allOccupiedError)
        {
            if (allOccupiedError.RowId.HasValue)
            {
                problem.Extensions["rowId"] = allOccupiedError.RowId.Value;
            }

            if (allOccupiedError.OccupiedPositionIds is not null)
            {
                problem.Extensions["occupiedPositionIds"] = allOccupiedError.OccupiedPositionIds;
            }

            problem.Extensions["occupiedCount"] = allOccupiedError.OccupiedCount;
        }
        else if (error is StaleConfirmationSnapshotError staleSnapshotError)
        {
            problem.Extensions["staleSnapshotReason"] = staleSnapshotError.StaleSnapshotReason;
        }
        else if (error is StorageLogicalCapacityExceededError logicalCapacityError)
        {
            problem.Extensions["logicalAllocatedBytes"] = logicalCapacityError.LogicalAllocatedBytes;
            problem.Extensions["outstandingWriterLiabilityBytes"] = logicalCapacityError.OutstandingWriterLiabilityBytes;
            problem.Extensions["worstCaseAdmissionBytes"] = logicalCapacityError.WorstCaseAdmissionBytes;
            problem.Extensions["maxVolumeBytes"] = logicalCapacityError.MaxVolumeBytes;
        }
        else if (error.Type == ErrorType.Validation)
        {
            problem.Extensions["errors"] = new Dictionary<string, string[]>
            {
                [string.Empty] = [error.Description],
            };
            problem.Extensions["validationErrors"] = new List<ValidationErrorItem>
            {
                new(string.Empty, error.Code, error.Description),
            };
        }

        return new ObjectResult(problem) { StatusCode = status };
    }

    private static bool IsRetryableStorage503(string code) =>
        string.Equals(code, StorageErrors.BlobUnavailable.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.DecoderBusy.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.IngressBusy.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.CapacityUnknownOrExceeded.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.LockTimeout.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.LockCancelled.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.DatabaseUnavailable.Code, StringComparison.Ordinal)
        || string.Equals(code, StorageErrors.CommitAmbiguous.Code, StringComparison.Ordinal);
}
