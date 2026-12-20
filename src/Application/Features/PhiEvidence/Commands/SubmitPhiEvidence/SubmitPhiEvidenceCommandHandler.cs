using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence.Commands.SubmitPhiEvidence;

internal sealed class SubmitPhiEvidenceCommandHandler(
    IPhiEvidenceRepository repository,
    IPhiEvidenceQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<SubmitPhiEvidenceCommand, Result<PhiEvidenceMutationResponse>>
{
    public async Task<Result<PhiEvidenceMutationResponse>> Handle(SubmitPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = await PhiEvidenceScopeHelper.FindOwnerScopeAsync(queries, currentUser, request.CropSeasonId, ct);
        if (scope is null)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        await queries.LockRegionAsync(scope.ZoneId, ct);
        var evidence = PhiEvidenceDocument.Create(scope.CropSeasonId, scope.ZoneId, scope.VarietyId,
            request.Kind, request.DeliveryLotId, request.InputProductId, request.TaskResourceId);
        var validated = await PhiEvidenceScopeHelper.ValidateAsync(queries, timeProvider, scope, evidence, request.Content!, ct);
        if (validated.IsFailure)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(validated.Error);
        }

        if (request.TaskResourceId is { } resourceId
            && await queries.HasResourceEvidenceAsync(scope.ZoneId, resourceId, request.Kind, ct))
        {
            return Result.Failure<PhiEvidenceMutationResponse>(PhiEvidenceErrors.ApplicationAlreadyRecorded);
        }

        var revision = evidence.Submit(request.Content!.ToDomain(), currentUser.Id, timeProvider.GetUtcNow());
        await repository.AddDocumentAsync(evidence, ct);
        await repository.AddRevisionAsync(revision, ct);
        return Result.Success(new PhiEvidenceMutationResponse(evidence, revision));
    }
}
