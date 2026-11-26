using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Plants;
using HQSCare.Domain.Common;
using Microsoft.AspNetCore.Mvc;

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
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };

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
}
