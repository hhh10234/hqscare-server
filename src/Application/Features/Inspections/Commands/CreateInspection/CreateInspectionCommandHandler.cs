using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Inspections.Common;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.Inspections.Commands.CreateInspection;

internal sealed class CreateInspectionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    ICareActionRepository careActionRepository,
    IInspectionResultRepository inspectionResultRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CreateInspectionCommand, Result<InspectionDetailResponse>>
{
    private static readonly TimeZoneInfo VietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById(VietnamTime.TimeZoneId);

    public async Task<Result<InspectionDetailResponse>> Handle(
        CreateInspectionCommand request,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();
        var todayInVietnam = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, VietnamTimeZone).DateTime);

        // SPEC §10.2: future inspectionDate is rejected pre-DB as business root Inspection.FutureDateNotAllowed.
        if (request.InspectionDate!.Value > todayInVietnam)
        {
            return Result.Failure<InspectionDetailResponse>(InspectionResultErrors.FutureDateNotAllowed);
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<InspectionDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        InspectionResult? existing = null;
        if (request.ExistingInspectionId is { } inspectionId)
        {
            existing = await inspectionResultRepository.GetByIdAsync(inspectionId, cancellationToken);
            if (existing is null || existing.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<InspectionDetailResponse>(InspectionResultErrors.NotFound(inspectionId));
            }

            if (!RowVersionHelper.TryParse(request.RowVersion, out var original) || !existing.RowVersion.AsSpan().SequenceEqual(original))
            {
                return Result.Failure<InspectionDetailResponse>(CommonErrors.ConcurrencyConflict);
            }
        }

        if (!WireEnumParser.TryParseExact<InspectionScope>(request.Scope, out var scope) ||
            !WireEnumParser.TryParseExact<InspectionOutcome>(request.Result, out var outcome))
        {
            return Result.Failure<InspectionDetailResponse>(InspectionResultErrors.InvalidScope);
        }

        Zone? targetZone = null;
        PlantingRow? targetRow = null;
        Zone? targetRowZone = null;
        Plant? targetPlant = null;
        string? ancestorZoneName = null;
        string? ancestorRowName = null;
        string? targetPlantCode = null;

        switch (scope)
        {
            case InspectionScope.Zone:
                targetZone = await zoneRepository.GetByIdAsync(request.TargetZoneId!.Value, cancellationToken);
                if (targetZone is null || targetZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<InspectionDetailResponse>(ZoneErrors.NotFound(request.TargetZoneId.Value));
                }

                ancestorZoneName = targetZone.ZoneName;
                break;

            case InspectionScope.Row:
                targetRow = await plantingRowRepository.GetByIdAsync(request.TargetRowId!.Value, cancellationToken);
                targetRowZone = targetRow is not null ? await zoneRepository.GetByIdAsync(targetRow.ZoneId, cancellationToken) : null;
                if (targetRow is null || targetRowZone is null || targetRowZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<InspectionDetailResponse>(PlantingRowErrors.NotFound(request.TargetRowId.Value));
                }

                ancestorZoneName = targetRowZone.ZoneName;
                ancestorRowName = targetRow.RowName;
                break;

            case InspectionScope.Plant:
                var plants = await plantRepository.GetByIdsWithHierarchyAsync([request.TargetPlantId!.Value], cancellationToken);
                targetPlant = plants.Count > 0 ? plants[0] : null;
                var plantZone = targetPlant?.PlantPosition?.PlantingRow?.Zone;
                if (targetPlant is null || plantZone is null || plantZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<InspectionDetailResponse>(PlantErrors.NotFound(request.TargetPlantId.Value));
                }

                ancestorZoneName = plantZone.ZoneName;
                ancestorRowName = targetPlant.PlantPosition?.PlantingRow?.RowName;
                targetPlantCode = targetPlant.PlantPosition is not null
                    ? $"P-{targetPlant.PlantPosition.PositionCode.ToString(CultureInfo.InvariantCulture)}"
                    : null;
                break;
        }

        CareAction? plannedCareAction = null;
        if (request.PlannedCareActionId.HasValue)
        {
            plannedCareAction = await careActionRepository.GetByIdWithOwnershipGraphAsync(
                request.PlannedCareActionId.Value,
                cancellationToken);

            var lifecycle = plannedCareAction?.SeasonalStage?.LifecycleStage?.VarietyLifecycle;
            var isAccessibleForOrchard = lifecycle is not null
                && lifecycle.Status == ProtocolLifecycleStatus.Published
                && (lifecycle.ScopeType == ProtocolScopeType.AllVarietyOrchards
                    || lifecycle.Adoptions.Any(a => a.MemberOrchardId == orchard.Id));
            if (plannedCareAction is null || !isAccessibleForOrchard)
            {
                return Result.Failure<InspectionDetailResponse>(
                    CareActionErrors.NotFound(request.PlannedCareActionId.Value));
            }
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        var inspectionResult = InspectionResult.Create(
            orchard.Id,
            request.InspectionDate.Value,
            scope,
            outcome,
            todayInVietnam,
            request.TargetZoneId,
            targetZone,
            request.TargetRowId,
            targetRow,
            targetRowZone,
            request.TargetPlantId,
            targetPlant,
            request.PlannedCareActionId,
            plannedCareAction,
            normalizedNotes);

        if (inspectionResult.IsFailure)
        {
            return Result.Failure<InspectionDetailResponse>(inspectionResult.Error);
        }

        var entity = inspectionResult.Value;
        var before = existing is null ? null : Snapshot(existing);
        var hasFindings = existing is not null
            && await inspectionResultRepository.HasFindingsAsync(existing.Id, cancellationToken);
        if (existing is null)
        {
            await inspectionResultRepository.AddAsync(entity, cancellationToken);
        }
        else
        {
            var corrected = existing.Correct(entity, hasFindings);
            if (corrected.IsFailure)
            {
                return Result.Failure<InspectionDetailResponse>(corrected.Error);
            }
            entity = existing;
        }

        var after = Snapshot(entity);
        if (before != after)
        {
            var history = ChangeHistory.Create(
                "InspectionResult",
                entity.Id,
                existing is null ? "Create" : "Update",
                existing is null ? null : "InspectionDetails",
                before,
                existing is null ? JsonSerializer.Serialize(new
                {
                    entity.InspectionDate,
                    Scope = entity.Scope.ToString(),
                    Result = entity.Result.ToString(),
                    entity.PlannedCareActionId
                }) : after,
                request.Reason?.Trim(),
                currentUser.Id,
                ActorType.User,
                utcNow,
                clientIpProvider.ClientIp);
            await changeHistoryRepository.AddAsync(history, cancellationToken);
        }

        return Result.Success(new InspectionDetailResponse(
            () => entity.CreatedAt != default ? entity.CreatedAt : utcNow,
            () => Convert.ToBase64String(entity.RowVersion))
        {
            Id = entity.Id,
            MemberOrchardId = entity.MemberOrchardId,
            InspectionDate = entity.InspectionDate,
            Scope = entity.Scope,
            TargetZoneId = entity.TargetZoneId,
            TargetRowId = entity.TargetRowId,
            TargetPlantId = entity.TargetPlantId,
            AncestorZoneName = ancestorZoneName,
            AncestorRowName = ancestorRowName,
            TargetPlantCode = targetPlantCode,
            PlannedCareActionId = entity.PlannedCareActionId,
            Result = entity.Result,
            Notes = entity.Notes,
            HasFindings = hasFindings
        });
    }

    private static string Snapshot(InspectionResult entity) => JsonSerializer.Serialize(new
    {
        entity.InspectionDate,
        Scope = entity.Scope.ToString(),
        Result = entity.Result.ToString(),
        entity.PlannedCareActionId,
        entity.TargetZoneId,
        entity.TargetRowId,
        entity.TargetPlantId,
        entity.Notes
    });
}
