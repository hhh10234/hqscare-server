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

namespace HQSCare.Application.Features.Findings.Commands.ResolveFinding;

internal sealed class ResolveFindingCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingRepository findingRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<ResolveFindingCommand, Result<FindingDetailResponse>>
{
    public async Task<Result<FindingDetailResponse>> Handle(
        ResolveFindingCommand request,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<FindingDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var finding = await findingRepository.GetWithObservationsByIdAsync(request.FindingId, cancellationToken);
        if (finding is null || finding.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<FindingDetailResponse>(FindingErrors.NotFound(request.FindingId));
        }

        // SPEC §10.4: stale OCC token check strictly precedes terminal Resolved check.
        if (!RowVersionHelper.TryParse(request.RowVersion, out var expectedRowVersion) ||
            !finding.RowVersion.SequenceEqual(expectedRowVersion))
        {
            return Result.Failure<FindingDetailResponse>(CommonErrors.ConcurrencyConflict);
        }

        var oldStatus = finding.Status.ToString();
        var normalizedConcluding = string.IsNullOrWhiteSpace(request.ConcludingObservation)
            ? null
            : request.ConcludingObservation.Trim();

        var resolveResult = finding.Resolve(request.ResolvedDate!.Value, normalizedConcluding);
        if (resolveResult.IsFailure)
        {
            return Result.Failure<FindingDetailResponse>(resolveResult.Error);
        }

        findingRepository.TouchRowVersion(finding, expectedRowVersion);

        var history = ChangeHistory.Create(
            "Finding",
            finding.Id,
            "StatusChange",
            "Status,ResolvedDate",
            JsonSerializer.Serialize(new { Status = oldStatus }),
            JsonSerializer.Serialize(new
            {
                Status = finding.Status.ToString(),
                finding.ResolvedDate,
                HasConcludingObservation = normalizedConcluding is not null
            }),
            null,
            currentUser.Id,
            ActorType.User,
            utcNow,
            clientIpProvider.ClientIp);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        var totalObservations = finding.Observations.Count;
        var observations = finding.Observations
            .OrderByDescending(o => o.ObservationDate)
            .ThenByDescending(o => o.Id)
            .Take(50)
            .Select(o => new ObservationItem
            {
                Id = o.Id,
                ObservationDate = o.ObservationDate,
                Observation = o.Observation
            })
            .ToList();

        var ancestorZoneName = finding.AffectedScope switch
        {
            InspectionScope.Zone => finding.AffectedZone?.ZoneName,
            InspectionScope.Row => finding.AffectedRow?.Zone?.ZoneName,
            InspectionScope.Plant => finding.AffectedPlant?.PlantPosition?.PlantingRow?.Zone?.ZoneName,
            _ => null
        };

        var ancestorRowName = finding.AffectedScope switch
        {
            InspectionScope.Row => finding.AffectedRow?.RowName,
            InspectionScope.Plant => finding.AffectedPlant?.PlantPosition?.PlantingRow?.RowName,
            _ => null
        };

        var affectedPlantCode = finding.AffectedScope == InspectionScope.Plant &&
            finding.AffectedPlant?.PlantPosition is { } position
            ? $"P-{position.PositionCode.ToString(CultureInfo.InvariantCulture)}"
            : null;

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
            TotalObservationCount = totalObservations,
            IsObservationListTruncated = totalObservations > 50,
            Observations = observations,
            TotalCorrectiveTaskCount = 0,
            IsCorrectiveTaskListTruncated = false,
            LinkedCorrectiveTasks = []
        });
    }
}
