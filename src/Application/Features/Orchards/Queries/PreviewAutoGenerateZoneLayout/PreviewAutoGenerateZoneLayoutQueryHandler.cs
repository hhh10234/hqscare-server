using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewAutoGenerateZoneLayout;

internal sealed class PreviewAutoGenerateZoneLayoutQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    ICurrentUser currentUser)
    : IRequestHandler<PreviewAutoGenerateZoneLayoutQuery, Result<AutoGenerateZoneLayoutPreviewResponse>>
{
    public async Task<Result<AutoGenerateZoneLayoutPreviewResponse>> Handle(
        PreviewAutoGenerateZoneLayoutQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutPreviewResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<AutoGenerateZoneLayoutPreviewResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutPreviewResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        var existingRows = await plantingRowRepository.GetByZoneIdAsync(zone.Id, ct);
        if (existingRows.Count > 0)
        {
            return Result.Failure<AutoGenerateZoneLayoutPreviewResponse>(ZoneErrors.AlreadyHasPlantingRows);
        }

        var calcResult = ZoneAutoLayoutCalculator.Calculate(zone.ZonePolygon, request, ct);
        if (calcResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutPreviewResponse>(calcResult.Error);
        }

        var layout = calcResult.Value;
        var previewRows = layout.Rows
            .Select(r => new AutoGenerateRowPreviewItemResponse(
                r.RowName,
                GeoJsonLineStringParser.FromLineString(r.RowLineGeometry)!,
                r.LengthMeters,
                r.Positions.Select(p => new PositionCoordinates(p.X, p.Y)).ToList()))
            .ToList();

        return Result.Success(new AutoGenerateZoneLayoutPreviewResponse(
            previewRows,
            layout.TotalRowCount,
            layout.TotalPositionCount,
            layout.EffectiveBearingDegrees,
            RowVersionHelper.ToBase64(zone.RowVersion)));
    }
}
