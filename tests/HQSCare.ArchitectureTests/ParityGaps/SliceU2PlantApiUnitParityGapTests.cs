using HQSCare.Api.Errors;
using HQSCare.Api.Extensions;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests.ParityGaps;

[TestFixture]
public sealed class SliceU2PlantApiUnitParityGapTests
{
    private static DefaultHttpContext CreateHttpContext(string traceIdentifier) =>
        new()
        {
            TraceIdentifier = traceIdentifier,
        };

    // UT-PLG-029 (API portion): ToCreatedResult(null, httpContext) returns 201 CreatedResult with empty Location
    [Test]
    public void ResultExtensions_ToCreatedResult_WhenSuccessWithNullUri_ShouldReturnCreatedWithEmptyLocation()
    {
        var plantId = Guid.NewGuid();
        var positionId = Guid.NewGuid();
        var response = new RegisterPlantsResponseDto(
            RegisteredCount: 1,
            RegisteredPlantIds: [plantId],
            RegisteredPositionIds: [positionId],
            SkippedOccupiedCount: 0,
            SkippedOccupiedPositionIds: []);

        var httpContext = CreateHttpContext("trace-plg-029-created");
        var actionResult = Result.Success(response).ToCreatedResult(null, httpContext);

        Assert.That(actionResult, Is.InstanceOf<CreatedResult>());
        var created = (CreatedResult)actionResult;

        Assert.Multiple(() =>
        {
            Assert.That(created.StatusCode, Is.EqualTo(StatusCodes.Status201Created));
            Assert.That(created.Location, Is.Empty);
            Assert.That(created.Value, Is.SameAs(response));
        });
    }

    // UT-PLG-029 (API portion): OccupiedPositionsConfirmationRequiredError ProblemDetails extensions
    [Test]
    public void ResultExtensions_ToCreatedResult_WhenConfirmationRequired_ShouldPopulateConfirmationExtensions()
    {
        Guid[] occupiedIds = [Guid.NewGuid(), Guid.NewGuid()];
        const string snapshotToken = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        var error = new OccupiedPositionsConfirmationRequiredError(
            occupiedIds,
            remainingEmptyCount: 3,
            confirmationSnapshotToken: snapshotToken);

        var httpContext = CreateHttpContext("trace-plg-029-confirm");
        var actionResult = Result.Failure<RegisterPlantsResponseDto>(error).ToCreatedResult(null, httpContext);

        Assert.That(actionResult, Is.InstanceOf<ObjectResult>());
        var objectResult = (ObjectResult)actionResult;
        Assert.That(objectResult.Value, Is.InstanceOf<ProblemDetails>());
        var problem = (ProblemDetails)objectResult.Value!;

        var hasErrorCode = problem.Extensions.TryGetValue("errorCode", out var errorCodeObj);
        var hasTraceId = problem.Extensions.TryGetValue("traceId", out var traceIdObj);
        var hasOccupiedIds = problem.Extensions.TryGetValue("occupiedPositionIds", out var occupiedIdsObj);
        var hasOccupiedCount = problem.Extensions.TryGetValue("occupiedCount", out var occupiedCountObj);
        var hasRemaining = problem.Extensions.TryGetValue("remainingEmptyCount", out var remainingObj);
        var hasToken = problem.Extensions.TryGetValue("confirmationSnapshotToken", out var tokenObj);

        Assert.Multiple(() =>
        {
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(problem.Status, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(problem.Type, Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(problem.Title, Is.EqualTo(error.Description));
            Assert.That(problem.Detail, Is.EqualTo(error.Description));
            Assert.That(hasErrorCode, Is.True);
            Assert.That(errorCodeObj, Is.EqualTo(PlantErrors.OccupiedPositionsConfirmationRequiredCode));
            Assert.That(hasTraceId, Is.True);
            Assert.That(traceIdObj, Is.EqualTo(httpContext.GetTraceId()));
            Assert.That(hasOccupiedIds, Is.True);
            Assert.That(occupiedIdsObj, Is.EqualTo(occupiedIds));
            Assert.That(hasOccupiedCount, Is.True);
            Assert.That(occupiedCountObj, Is.EqualTo(2));
            Assert.That(hasRemaining, Is.True);
            Assert.That(remainingObj, Is.EqualTo(3));
            Assert.That(hasToken, Is.True);
            Assert.That(tokenObj, Is.EqualTo(snapshotToken));
        });
    }

    // UT-PLG-029 (API portion): PositionRequiresReplacementError ProblemDetails extensions
    [Test]
    public void ResultExtensions_ToCreatedResult_WhenPositionRequiresReplacement_ShouldPopulateReplacementExtension()
    {
        Guid[] historicalIds = [Guid.NewGuid()];
        var error = new PositionRequiresReplacementError(historicalIds);

        var httpContext = CreateHttpContext("trace-plg-029-replace");
        var actionResult = Result.Failure<RegisterPlantsResponseDto>(error).ToCreatedResult(null, httpContext);

        Assert.That(actionResult, Is.InstanceOf<ObjectResult>());
        var objectResult = (ObjectResult)actionResult;
        Assert.That(objectResult.Value, Is.InstanceOf<ProblemDetails>());
        var problem = (ProblemDetails)objectResult.Value!;

        var hasErrorCode = problem.Extensions.TryGetValue("errorCode", out var errorCodeObj);
        var hasTraceId = problem.Extensions.TryGetValue("traceId", out var traceIdObj);
        var hasReplacementIds = problem.Extensions.TryGetValue("requiresReplacementPositionIds", out var replacementIdsObj);

        Assert.Multiple(() =>
        {
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(problem.Type, Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(hasErrorCode, Is.True);
            Assert.That(errorCodeObj, Is.EqualTo(PlantErrors.PositionRequiresReplacementCode));
            Assert.That(hasTraceId, Is.True);
            Assert.That(traceIdObj, Is.EqualTo(httpContext.GetTraceId()));
            Assert.That(hasReplacementIds, Is.True);
            Assert.That(replacementIdsObj, Is.EqualTo(historicalIds));
        });
    }

    // UT-PLG-029 (API portion): AllPositionsOccupiedError ProblemDetails extensions for SelectedPositions and AllEmptyInRow
    [Test]
    public void ResultExtensions_ToCreatedResult_WhenAllPositionsOccupied_ShouldPopulateModeSpecificExtensions()
    {
        Guid[] selectedOccupiedIds = [Guid.NewGuid(), Guid.NewGuid()];
        var selectedError = AllPositionsOccupiedError.ForSelected(selectedOccupiedIds);
        var selectedContext = CreateHttpContext("trace-plg-029-occ-selected");
        var selectedResult = (ObjectResult)Result.Failure<RegisterPlantsResponseDto>(selectedError)
            .ToCreatedResult(null, selectedContext);
        var selectedProblem = (ProblemDetails)selectedResult.Value!;

        var hasSelectedCode = selectedProblem.Extensions.TryGetValue("errorCode", out var selectedCodeObj);
        var hasSelectedIds = selectedProblem.Extensions.TryGetValue("occupiedPositionIds", out var selectedIdsObj);
        var hasSelectedCount = selectedProblem.Extensions.TryGetValue("occupiedCount", out var selectedCountObj);

        var rowId = Guid.NewGuid();
        var allEmptyError = AllPositionsOccupiedError.ForAllEmpty(rowId, occupiedCount: 12);
        var allEmptyContext = CreateHttpContext("trace-plg-029-occ-row");
        var allEmptyResult = (ObjectResult)Result.Failure<RegisterPlantsResponseDto>(allEmptyError)
            .ToCreatedResult(null, allEmptyContext);
        var allEmptyProblem = (ProblemDetails)allEmptyResult.Value!;

        var hasAllEmptyCode = allEmptyProblem.Extensions.TryGetValue("errorCode", out var allEmptyCodeObj);
        var hasRowId = allEmptyProblem.Extensions.TryGetValue("rowId", out var rowIdObj);
        var hasAllEmptyCount = allEmptyProblem.Extensions.TryGetValue("occupiedCount", out var allEmptyCountObj);

        Assert.Multiple(() =>
        {
            Assert.That(selectedResult.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(hasSelectedCode, Is.True);
            Assert.That(selectedCodeObj, Is.EqualTo(PlantErrors.AllPositionsOccupiedCode));
            Assert.That(hasSelectedIds, Is.True);
            Assert.That(selectedIdsObj, Is.EqualTo(selectedOccupiedIds));
            Assert.That(hasSelectedCount, Is.True);
            Assert.That(selectedCountObj, Is.EqualTo(2L));
            Assert.That(selectedProblem.Extensions.ContainsKey("rowId"), Is.False);

            Assert.That(allEmptyResult.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(hasAllEmptyCode, Is.True);
            Assert.That(allEmptyCodeObj, Is.EqualTo(PlantErrors.AllPositionsOccupiedCode));
            Assert.That(hasRowId, Is.True);
            Assert.That(rowIdObj, Is.EqualTo(rowId));
            Assert.That(hasAllEmptyCount, Is.True);
            Assert.That(allEmptyCountObj, Is.EqualTo(12L));
            Assert.That(allEmptyProblem.Extensions.ContainsKey("occupiedPositionIds"), Is.False);
        });
    }

    // UT-PLG-029 (API portion): StaleConfirmationSnapshotError ProblemDetails extensions
    [Test]
    public void ResultExtensions_ToCreatedResult_WhenStaleConfirmationSnapshot_ShouldPopulateStaleReasonExtension()
    {
        var error = new StaleConfirmationSnapshotError();
        var httpContext = CreateHttpContext("trace-plg-029-stale");
        var actionResult = Result.Failure<RegisterPlantsResponseDto>(error).ToCreatedResult(null, httpContext);

        Assert.That(actionResult, Is.InstanceOf<ObjectResult>());
        var objectResult = (ObjectResult)actionResult;
        Assert.That(objectResult.Value, Is.InstanceOf<ProblemDetails>());
        var problem = (ProblemDetails)objectResult.Value!;

        var hasErrorCode = problem.Extensions.TryGetValue("errorCode", out var errorCodeObj);
        var hasTraceId = problem.Extensions.TryGetValue("traceId", out var traceIdObj);
        var hasStaleReason = problem.Extensions.TryGetValue("staleSnapshotReason", out var staleReasonObj);

        Assert.Multiple(() =>
        {
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status409Conflict));
            Assert.That(problem.Type, Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(hasErrorCode, Is.True);
            Assert.That(errorCodeObj, Is.EqualTo(PlantErrors.StaleConfirmationSnapshotCode));
            Assert.That(hasTraceId, Is.True);
            Assert.That(traceIdObj, Is.EqualTo(httpContext.GetTraceId()));
            Assert.That(hasStaleReason, Is.True);
            Assert.That(staleReasonObj, Is.EqualTo(StaleConfirmationSnapshotError.DefaultReason));
        });
    }
}
