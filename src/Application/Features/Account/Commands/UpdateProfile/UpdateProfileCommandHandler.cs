using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.UpdateProfile;

internal sealed class UpdateProfileCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IChangeHistoryRepository changeHistoryRepository,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateProfileCommand, Result>
{
    public async Task<Result> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var user = await userRepository.GetByIdAsync(userId, request.RowVersion, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        var trimmedFullName = request.FullName.Trim();
        var normalizedPhone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        if (request.RowVersion is not null && !user.RowVersion.SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (user.Role == Roles.OrchardOwner && normalizedPhone is null)
        {
            return Result.Failure(ValidationError.FromItems([
                new ValidationErrorItem("phoneNumber", UserValidationCodes.PhoneNumberRequired, "Phone number is required for orchard owners.")
            ]));
        }

        var fullNameChanged = !string.Equals(user.FullName, trimmedFullName, StringComparison.Ordinal);
        var phoneChanged = !string.Equals(user.PhoneNumber, normalizedPhone, StringComparison.Ordinal);

        if (!fullNameChanged && !phoneChanged)
        {
            return Result.Success();
        }

        if (phoneChanged && normalizedPhone is not null &&
            await userRepository.ExistsByPhoneNumberAsync(normalizedPhone, userId, cancellationToken))
        {
            return Result.Failure(UserErrors.PhoneNumberAlreadyExists);
        }

        string changedFields;
        string oldValues;
        string newValues;

        if (fullNameChanged && phoneChanged)
        {
            changedFields = "FullName,PhoneNumber";
            oldValues = JsonSerializer.Serialize(new { user.FullName, user.PhoneNumber });
            user.UpdateProfile(trimmedFullName, normalizedPhone);
            newValues = JsonSerializer.Serialize(new { user.FullName, user.PhoneNumber });
        }
        else if (fullNameChanged)
        {
            changedFields = "FullName";
            oldValues = JsonSerializer.Serialize(new { user.FullName });
            user.UpdateProfile(trimmedFullName, user.PhoneNumber);
            newValues = JsonSerializer.Serialize(new { user.FullName });
        }
        else
        {
            changedFields = "PhoneNumber";
            oldValues = JsonSerializer.Serialize(new { user.PhoneNumber });
            user.UpdateProfile(user.FullName, normalizedPhone);
            newValues = JsonSerializer.Serialize(new { user.PhoneNumber });
        }

        var changeHistory = ChangeHistory.Create(
            entityType: "User",
            entityId: userId,
            action: "Update",
            changedFields: changedFields,
            oldValues: oldValues,
            newValues: newValues,
            reason: "User profile updated",
            changedBy: userId,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(changeHistory, cancellationToken);

        return Result.Success();
    }
}
