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

namespace HQSCare.Application.Features.Findings.Commands.AddFindingObservation;

internal sealed class AddFindingObservationCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingRepository findingRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<AddFindingObservationCommand, Result<FindingObservationResponse>>
{
    public async Task<Result<FindingObservationResponse>> Handle(
        AddFindingObservationCommand request,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<FindingObservationResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var finding = await findingRepository.GetWithObservationsByIdAsync(request.FindingId, cancellationToken);
        if (finding is null || finding.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<FindingObservationResponse>(FindingErrors.NotFound(request.FindingId));
        }

        // SPEC §10.4: stale OCC token check strictly precedes terminal Resolved check.
        if (!RowVersionHelper.TryParse(request.RowVersion, out var expectedRowVersion) ||
            !finding.RowVersion.SequenceEqual(expectedRowVersion))
        {
            return Result.Failure<FindingObservationResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (finding.Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure<FindingObservationResponse>(finding.GetReadOnlyError());
        }

        var normalizedObservation = request.Observation!.Trim();
        var obsResult = finding.AddObservation(request.ObservationDate!.Value, normalizedObservation);
        if (obsResult.IsFailure)
        {
            return Result.Failure<FindingObservationResponse>(obsResult.Error);
        }

        findingRepository.TouchRowVersion(finding, expectedRowVersion);

        var obs = obsResult.Value;
        var history = ChangeHistory.Create(
            "Finding",
            finding.Id,
            "Update",
            "Observations",
            null,
            JsonSerializer.Serialize(new
            {
                ObservationId = obs.Id,
                obs.ObservationDate,
                obs.Observation
            }),
            null,
            currentUser.Id,
            ActorType.User,
            utcNow,
            clientIpProvider.ClientIp);
        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new FindingObservationResponse(() => RowVersionHelper.ToBase64(finding.RowVersion))
        {
            Id = obs.Id,
            FindingId = finding.Id,
            ObservationDate = obs.ObservationDate,
            Observation = obs.Observation
        });
    }
}
