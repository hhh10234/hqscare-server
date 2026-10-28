using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;

internal sealed class UpdateMemberOrchardInformationCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateMemberOrchardInformationCommand, Result>
{
    public async Task<Result> Handle(
        UpdateMemberOrchardInformationCommand request, CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetForUpdateAsync(
            request.Id, request.RowVersion, cancellationToken);
        if (orchard is null)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(request.Id));
        }

        if (!orchard.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var before = new
        {
            orchard.OrchardName, orchard.Address, orchard.ApproximateArea, orchard.ContactInformation
        };

        var nameMatch = await orchardRepository.GetByNameAsync(
            request.OrchardName.Trim(), request.Id, cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure(MemberOrchardErrors.NameAlreadyExists(
                nameMatch.OrchardName, nameMatch.OrchardCode));
        }

        orchard.UpdateDetails(
            request.OrchardName, request.Address, request.ApproximateArea, request.ContactInformation);

        List<string> changedFields = [];
        if (before.OrchardName != orchard.OrchardName)
        {
            changedFields.Add(nameof(MemberOrchard.OrchardName));
        }

        if (before.Address != orchard.Address)
        {
            changedFields.Add(nameof(MemberOrchard.Address));
        }

        if (before.ApproximateArea != orchard.ApproximateArea)
        {
            changedFields.Add(nameof(MemberOrchard.ApproximateArea));
        }

        if (before.ContactInformation != orchard.ContactInformation)
        {
            changedFields.Add(nameof(MemberOrchard.ContactInformation));
        }

        if (changedFields.Count == 0)
        {
            return Result.Success();
        }

        var after = new
        {
            orchard.OrchardName, orchard.Address, orchard.ApproximateArea, orchard.ContactInformation
        };
        var history = ChangeHistory.Create(
            entityType: nameof(MemberOrchard),
            entityId: orchard.Id,
            action: "Update",
            changedFields: string.Join(",", changedFields),
            oldValues: JsonSerializer.Serialize(before),
            newValues: JsonSerializer.Serialize(after),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, cancellationToken);
        return Result.Success();
    }
}
