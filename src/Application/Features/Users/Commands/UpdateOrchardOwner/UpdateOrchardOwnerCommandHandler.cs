using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;

internal sealed class UpdateOrchardOwnerCommandHandler(
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateOrchardOwnerCommand, Result>
{
    public async Task<Result> Handle(UpdateOrchardOwnerCommand request, CancellationToken cancellationToken)
    {
        var targetUserId = request.TargetUserId;
        var user = await userRepository.GetByIdAsync(targetUserId, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(targetUserId));
        }

        if (user.Role != Roles.OrchardOwner)
        {
            return Result.Failure(UserErrors.CannotModifyNonOrchardOwner);
        }

        // Stale-before-noop check
        if (request.RowVersion is null || !user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var isFullNameChanged = user.FullName != request.FullName;
        var isPhoneChanged = user.PhoneNumber != request.PhoneNumber;
        var isEmailChanged = user.Email != request.Email;

        if (!isFullNameChanged && !isPhoneChanged && !isEmailChanged)
        {
            // Valid no-op: no audit log, no version increment
            return Result.Success();
        }

        if (isPhoneChanged && await userRepository.ExistsByPhoneNumberAsync(request.PhoneNumber, targetUserId, cancellationToken))
        {
            return Result.Failure(UserErrors.PhoneNumberAlreadyExists);
        }

        if (isEmailChanged && await userRepository.ExistsByEmailAsync(request.Email, targetUserId, cancellationToken))
        {
            return Result.Failure(UserErrors.EmailAlreadyExists);
        }

        var changedFieldsList = new List<string>(3);
        var oldDict = new Dictionary<string, object?>(3);
        var newDict = new Dictionary<string, object?>(3);

        if (isFullNameChanged)
        {
            changedFieldsList.Add("FullName");
            oldDict["FullName"] = user.FullName;
            newDict["FullName"] = request.FullName;
        }

        if (isPhoneChanged)
        {
            changedFieldsList.Add("PhoneNumber");
            oldDict["PhoneNumber"] = user.PhoneNumber;
            newDict["PhoneNumber"] = request.PhoneNumber;
        }

        if (isEmailChanged)
        {
            changedFieldsList.Add("Email");
            oldDict["Email"] = user.Email;
            newDict["Email"] = request.Email;
        }

        var changedFields = string.Join(",", changedFieldsList);
        var oldValues = JsonSerializer.Serialize(oldDict);
        var newValues = JsonSerializer.Serialize(newDict);

        user.UpdateDetails(request.FullName, request.Email, request.PhoneNumber);

        var now = timeProvider.GetUtcNow();
        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: user.Id,
            action: "Update",
            changedFields: changedFields,
            oldValues: oldValues,
            newValues: newValues,
            reason: "Update orchard owner details by representative",
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now);

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        return Result.Success();
    }
}
