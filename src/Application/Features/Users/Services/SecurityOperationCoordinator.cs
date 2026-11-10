using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.Users.Services;

internal sealed class SecurityOperationCoordinator(
    ISecurityOperationStore store,
    IUserRepository users,
    ICurrentUser currentUser) : ISecurityOperationCoordinator
{
    public async Task<Result<SecurityOperationPreparation>> PrepareAsync(SecurityOperationRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!currentUser.IsInRole(Roles.CooperativeRepresentative))
        {
            return Result.Failure<SecurityOperationPreparation>(SecurityOperationErrors.NotAuthorized);
        }

        // This internal boundary accepts validated input only; HTTP validation remains at the endpoint.
        if (request.OperationId == Guid.Empty || request.TargetUserId == Guid.Empty || !Enum.IsDefined(request.Type))
        {
            throw new ArgumentException("Security operation identifiers and type must be valid.", nameof(request));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(request.Reason);
        var reason = request.Reason.Trim();
        if (reason.Length > SecurityOperation.MaxReasonLength)
        {
            throw new ArgumentException("Security operation reason exceeds the maximum length.", nameof(request));
        }

        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Reason = reason,
            RowVersion = request.OriginalTargetRowVersion
        })));

        // Replay must precede target/version checks: the original successful request may have changed the version.
        var existing = await store.FindAsync(request.OperationId, ct);
        if (existing is not null)
        {
            return Replay(existing, request, fingerprint);
        }

        var target = await users.GetByIdAsync(request.TargetUserId, ct);
        if (target is null)
        {
            return Result.Failure<SecurityOperationPreparation>(UserErrors.NotFound(request.TargetUserId));
        }

        if (target.Role != Roles.OrchardOwner)
        {
            return Result.Failure<SecurityOperationPreparation>(UserErrors.CannotModifyNonOrchardOwner);
        }

        if (request.Type != SecurityOperationType.Unlock
            && (request.OriginalTargetRowVersion is not { Length: 8 }
                || !target.RowVersion.SequenceEqual(request.OriginalTargetRowVersion)))
        {
            return Result.Failure<SecurityOperationPreparation>(CommonErrors.ConcurrencyConflict);
        }

        if (!target.IsActive)
        {
            return Result.Failure<SecurityOperationPreparation>(request.Type == SecurityOperationType.Deactivate
                ? UserErrors.StatusAlreadySet : UserErrors.AccountInactive);
        }

        var intent = await store.RecordIntentAsync(
            request.OperationId, request.TargetUserId, request.Type, fingerprint, reason, ct);
        return intent.Created
            ? Result.Success(new SecurityOperationPreparation(intent.Operation, IsReplay: false))
            : Replay(intent.Operation, request, fingerprint);
    }

    private Result<SecurityOperationPreparation> Replay(
        SecurityOperationSnapshot operation, SecurityOperationRequest request, string fingerprint)
    {
        if (operation.ActorId != currentUser.Id || operation.TargetUserId != request.TargetUserId
            || operation.Type != request.Type || operation.Fingerprint != fingerprint)
        {
            return Result.Failure<SecurityOperationPreparation>(SecurityOperationErrors.BindingConflict);
        }

        if (operation.Type == SecurityOperationType.Unlock)
        {
            return operation.UnlockState switch
            {
                SecurityOperationState.Applied => Result.Success(new SecurityOperationPreparation(operation, IsReplay: true)),
                SecurityOperationState.NoChange => Result.Failure<SecurityOperationPreparation>(UserErrors.AccountNotLocked),
                SecurityOperationState.Rejected => Result.Failure<SecurityOperationPreparation>(CommonErrors.ConcurrencyConflict),
                _ => Result.Failure<SecurityOperationPreparation>(SecurityOperationErrors.Pending)
            };
        }

        if (operation.BusinessCommittedAt is not null)
        {
            if (operation.Type == SecurityOperationType.Deactivate)
            {
                return Result.Success(new SecurityOperationPreparation(operation, IsReplay: true));
            }

            if (operation.UnlockState is SecurityOperationState.Applied or SecurityOperationState.NoChange)
            {
                return Result.Failure<SecurityOperationPreparation>(SecurityOperationErrors.CredentialAlreadyIssued);
            }
        }

        // A retry cannot acquire execution rights merely because the previous request stopped between checkpoints.
        return Result.Failure<SecurityOperationPreparation>(operation.RevocationState == SecurityOperationState.Rejected
            || operation.UnlockState == SecurityOperationState.Rejected
                ? CommonErrors.ConcurrencyConflict : SecurityOperationErrors.Pending);
    }
}
