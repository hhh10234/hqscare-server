using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;

internal sealed class PreviewPlantPositionsQueryHandler(
    IPlantPositionQueries plantPositionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<PreviewPlantPositionsQuery, Result<PlantPositionPreviewResponse>>
{
    private const int MaxPositionsBudget = 2000;
    private const int MaxRowLineVertices = 200;
    private const int MaxZoneVertices = 500;

    public async Task<Result<PlantPositionPreviewResponse>> Handle(
        PreviewPlantPositionsQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var snapshotResult = await plantPositionQueries.GetRowPreviewSnapshotAsync(
            request.OrchardId,
            request.ZoneId,
            request.RowId,
            currentUser.Id,
            ct);

        if (snapshotResult.IsFailure)
        {
            return Result.Failure<PlantPositionPreviewResponse>(snapshotResult.Error);
        }

        var snapshot = snapshotResult.Value;

        if (!snapshot.IsOrchardActive)
        {
            return Result.Failure<PlantPositionPreviewResponse>(MemberOrchardErrors.OrchardInactive);
        }

        // Tier 2: Geometry complexity guard
        if (snapshot.RowLineGeometry.NumPoints > MaxRowLineVertices ||
            snapshot.ZonePolygon.NumPoints > MaxZoneVertices)
        {
            return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var isGenerate = string.Equals(request.Mode, "Generate", StringComparison.OrdinalIgnoreCase);
        var existingCount = snapshot.ExistingPositions.Count;

        // Tier 3: Pre-materialization budget guard
        if (isGenerate)
        {
            if (existingCount > MaxPositionsBudget)
            {
                return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.ResourceBudgetExceeded);
            }

            // Generate-only plant guard
            if (snapshot.HasPlants)
            {
                return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.CannotRegenerateWithPlants);
            }

            // Reduction not supported guard
            if (request.Count < existingCount)
            {
                return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.ReductionNotSupported);
            }
        }
        else
        {
            if (existingCount > MaxPositionsBudget || existingCount + request.Count > MaxPositionsBudget)
            {
                return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.ResourceBudgetExceeded);
            }

            if (existingCount == 0)
            {
                return Result.Failure<PlantPositionPreviewResponse>(PlantPositionErrors.AppendRequiresExistingPositions);
            }
        }

        var calcResult = PlantPositionLayoutCalculator.Calculate(
            request.Mode,
            request.Count,
            snapshot.RowLineGeometry,
            snapshot.ZonePolygon,
            snapshot.ExistingPositions,
            ct);

        if (calcResult.IsFailure)
        {
            return Result.Failure<PlantPositionPreviewResponse>(calcResult.Error);
        }

        var calculation = calcResult.Value;

        var existingItems = snapshot.ExistingPositions
            .Select(p => new ExistingPositionSnapshotItem(
                p.Id,
                p.PositionCode,
                p.Coordinates.X,
                p.Coordinates.Y,
                Convert.ToBase64String(p.RowVersion)))
            .ToList();

        var candidateItems = calculation.Positions
            .Select(p => new CandidatePositionSnapshotItem(
                p.PositionCode,
                p.Coordinates.X,
                p.Coordinates.Y,
                p.ExpectedAction,
                p.ExistingPositionId))
            .ToList();

        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            request.OrchardId,
            request.ZoneId,
            request.RowId,
            request.Mode,
            request.Count,
            snapshot.RowLineGeometry,
            snapshot.ZoneRowVersion,
            snapshot.RowRowVersion,
            existingItems,
            candidateItems,
            calculation.SurplusPositionIds,
            ct);

        var previewPositions = calculation.Positions
            .Select(p => new PositionPreviewDto(
                p.PositionCode,
                new PositionCoordinatesDto(p.Coordinates.X, p.Coordinates.Y),
                p.MeasureAlongRow,
                p.ExpectedAction,
                p.ExistingPositionId))
            .ToList();

        var cannotReduceDueToHistory = calculation.SurplusPositionIds.Count > 0 && snapshot.AnyHistoryOnExistingPositions;

        return Result.Success(new PlantPositionPreviewResponse(
            request.Mode,
            request.Count,
            token,
            previewPositions,
            calculation.SurplusPositionIds.Count,
            calculation.SurplusPositionIds,
            cannotReduceDueToHistory,
            false,
            calculation.BoundingBox));
    }
}
