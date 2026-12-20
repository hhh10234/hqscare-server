using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.PhiEvidence.Common;

internal static class PhiEvidenceScopeHelper
{
    internal static Task<PhiEvidenceScope?> FindOwnerScopeAsync(
        IPhiEvidenceQueries queries,
        ICurrentUser currentUser,
        Guid cropSeasonId,
        CancellationToken ct) =>
        currentUser.IsInRole(Roles.OrchardOwner)
            ? queries.FindScopeAsync(cropSeasonId, currentUser.Id, ct)
            : Task.FromResult<PhiEvidenceScope?>(null);

    internal static Task<PhiEvidenceScope?> FindAuthorizedScopeAsync(
        IPhiEvidenceQueries queries,
        ICurrentUser currentUser,
        Guid cropSeasonId,
        CancellationToken ct)
    {
        if (currentUser.IsInRole(Roles.CooperativeRepresentative))
        {
            return queries.FindScopeAsync(cropSeasonId, ownerId: null, ct);
        }

        return currentUser.IsInRole(Roles.OrchardOwner)
            ? queries.FindScopeAsync(cropSeasonId, currentUser.Id, ct)
            : Task.FromResult<PhiEvidenceScope?>(null);
    }

    internal static async Task<Result> ValidateAsync(
        IPhiEvidenceQueries queries,
        TimeProvider timeProvider,
        PhiEvidenceScope scope,
        PhiEvidenceDocument evidence,
        PhiEvidenceInput input,
        CancellationToken ct)
    {
        var today = timeProvider.GetVietnamToday();
        if (!PhiEvidenceContentRules.MatchesKind(evidence, input, scope.StartDate, today))
        {
            return Result.Failure(PhiEvidenceErrors.InvalidContent);
        }

        if (evidence.DeliveryLotId is { } lotId
            && !await queries.CanSubstituteLotHarvestAsync(scope, lotId, input.Date!.Value, ct))
        {
            return Result.Failure(PhiEvidenceErrors.InvalidContent);
        }

        if (evidence.InputProductId is { } productId)
        {
            if (!await queries.HasProductAsync(productId, ct)
                || (input.LabelEvidenceRevisionId is { } labelId && !await queries.MatchesLabelRevisionAsync(scope, labelId, productId, ct)))
            {
                return Result.Failure(PhiEvidenceErrors.InvalidContent);
            }
        }

        if (evidence.TaskResourceId is { } resourceId)
        {
            var declaresNonPesticide = evidence.Kind == PhiEvidenceKind.NonPesticideMaterial;
            if (!await queries.MatchesResourceAsync(scope, resourceId, evidence.InputProductId, declaresNonPesticide, ct)
                || (declaresNonPesticide && await queries.HasResourceEvidenceAsync(scope.ZoneId, resourceId, PhiEvidenceKind.Application, ct)))
            {
                return Result.Failure(PhiEvidenceErrors.InvalidContent);
            }
        }

        return Result.Success();
    }
}
