using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Inspections.Common;

namespace HQSCare.Application.Features.Findings.Commands.CreateFinding;

internal sealed class CreateFindingCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    IInspectionResultRepository inspectionResultRepository,
    IFindingRepository findingRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CreateFindingCommand, Result<FindingDetailResponse>>
{
    public async Task<Result<FindingDetailResponse>> Handle(
        CreateFindingCommand request,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<FindingDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (!WireEnumParser.TryParseExact<InspectionScope>(request.AffectedScope, out var affectedScope))
        {
            return Result.Failure<FindingDetailResponse>(FindingErrors.InvalidScope);
        }

        Zone? affectedZone = null;
        PlantingRow? affectedRow = null;
        Zone? affectedRowZone = null;
        Plant? affectedPlant = null;
        string? ancestorZoneName = null;
        string? ancestorRowName = null;
        string? affectedPlantCode = null;

        switch (affectedScope)
        {
            case InspectionScope.Zone:
                affectedZone = await zoneRepository.GetByIdAsync(request.AffectedZoneId!.Value, cancellationToken);
                if (affectedZone is null || affectedZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<FindingDetailResponse>(ZoneErrors.NotFound(request.AffectedZoneId.Value));
                }

                ancestorZoneName = affectedZone.ZoneName;
                break;

            case InspectionScope.Row:
                affectedRow = await plantingRowRepository.GetByIdAsync(request.AffectedRowId!.Value, cancellationToken);
                affectedRowZone = affectedRow is not null ? await zoneRepository.GetByIdAsync(affectedRow.ZoneId, cancellationToken) : null;
                if (affectedRow is null || affectedRowZone is null || affectedRowZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<FindingDetailResponse>(PlantingRowErrors.NotFound(request.AffectedRowId.Value));
                }

                ancestorZoneName = affectedRowZone.ZoneName;
                ancestorRowName = affectedRow.RowName;
                break;

            case InspectionScope.Plant:
                var plants = await plantRepository.GetByIdsWithHierarchyAsync([request.AffectedPlantId!.Value], cancellationToken);
                affectedPlant = plants.Count > 0 ? plants[0] : null;
                var plantZone = affectedPlant?.PlantPosition?.PlantingRow?.Zone;
                if (affectedPlant is null || plantZone is null || plantZone.MemberOrchardId != orchard.Id)
                {
                    return Result.Failure<FindingDetailResponse>(PlantErrors.NotFound(request.AffectedPlantId.Value));
                }

                ancestorZoneName = plantZone.ZoneName;
                ancestorRowName = affectedPlant.PlantPosition?.PlantingRow?.RowName;
                affectedPlantCode = affectedPlant.PlantPosition is not null
                    ? $"P-{affectedPlant.PlantPosition.PositionCode.ToString(CultureInfo.InvariantCulture)}"
                    : null;
                break;
        }

        InspectionResult? linkedInspection = null;
        if (request.InspectionResultId.HasValue)
        {
            linkedInspection = await inspectionResultRepository.GetByIdAsync(request.InspectionResultId.Value, cancellationToken);
            if (linkedInspection is null || linkedInspection.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<FindingDetailResponse>(InspectionResultErrors.NotFound(request.InspectionResultId.Value));
            }
        }

        var normalizedDescription = request.Description!.Trim();
        var normalizedNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        var findingResult = Finding.Create(
            orchard.Id,
            request.RecordedDate!.Value,
            affectedScope,
            normalizedDescription,
            normalizedNotes,
            request.AffectedZoneId,
            affectedZone,
            request.AffectedRowId,
            affectedRow,
            affectedRowZone,
            request.AffectedPlantId,
            affectedPlant,
            request.InspectionResultId,
            linkedInspection);

        if (findingResult.IsFailure)
        {
            return Result.Failure<FindingDetailResponse>(findingResult.Error);
        }

        var finding = findingResult.Value;
        if (linkedInspection is not null)
        {
            inspectionResultRepository.TrackFindingLink(linkedInspection);
        }
        await findingRepository.AddAsync(finding, cancellationToken);

        var history = ChangeHistory.Create(
            "Finding",
            finding.Id,
            "Create",
            null,
            null,
            JsonSerializer.Serialize(new
            {
                finding.RecordedDate,
                AffectedScope = finding.AffectedScope.ToString(),
                Status = finding.Status.ToString(),
                finding.InspectionResultId
            }),
            null,
            currentUser.Id,
            ActorType.User,
            utcNow,
            clientIpProvider.ClientIp);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new FindingDetailResponse(() => RowVersionHelper.ToBase64(finding.RowVersion))
        {
            Id = finding.Id,
            MemberOrchardId = finding.MemberOrchardId,
            InspectionResultId = finding.InspectionResultId,
            AffectedScope = finding.AffectedScope,
            AffectedZoneId = finding.AffectedZoneId,
            AffectedRowId = finding.AffectedRowId,
            AffectedPlantId = finding.AffectedPlantId,
            AncestorZoneName = ancestorZoneName,
            AncestorRowName = ancestorRowName,
            AffectedPlantCode = affectedPlantCode,
            Description = finding.Description,
            Notes = finding.Notes,
            Status = finding.Status,
            RecordedDate = finding.RecordedDate,
            ResolvedDate = finding.ResolvedDate,
            TotalObservationCount = 0,
            IsObservationListTruncated = false,
            Observations = [],
            TotalCorrectiveTaskCount = 0,
            IsCorrectiveTaskListTruncated = false,
            LinkedCorrectiveTasks = []
        });
    }
}
