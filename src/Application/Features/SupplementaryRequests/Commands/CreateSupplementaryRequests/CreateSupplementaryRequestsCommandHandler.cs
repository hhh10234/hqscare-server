using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.SupplementaryRequests.Common;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using HQSCare.Application.Features.SupplementaryRequests.Validation;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;

internal sealed class CreateSupplementaryRequestsCommandHandler(ISupplementaryRequestContext context,
    ISupplementaryRequestRepository requests, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CreateSupplementaryRequestsCommand, Result<SupplementaryBatchResultResponse>>
{
    public async Task<Result<SupplementaryBatchResultResponse>> Handle(CreateSupplementaryRequestsCommand command, CancellationToken ct)
    {
        var loaded = await context.LoadAsync(command.OutputContractId, command.ItemId, command.Recipients.Select(r => r.MemberOrchardId).ToArray(), ct);
        if (loaded is null) { return Result.Failure<SupplementaryBatchResultResponse>(OutputContractErrors.NotFound(command.OutputContractId)); }
        if (loaded.Contract.Status != OutputContractStatus.Open) { return Result.Failure<SupplementaryBatchResultResponse>(OutputContract.NotOpenError(loaded.Contract.Status)); }
        var missing = command.Recipients.FirstOrDefault(r => !loaded.Owners.ContainsKey(r.MemberOrchardId));
        if (missing is not null)
        {
            return Result.Failure<SupplementaryBatchResultResponse>(loaded.UnavailableOrchards?.Contains(missing.MemberOrchardId) == true
                ? OfferResponseErrors.OrchardNotAvailable
                : MemberOrchardErrors.NotFound(missing.MemberOrchardId));
        }
        var today = clock.GetVietnamToday();
        if (command.DeliveryDeadline!.Value < today)
        {
            return Result.Failure<SupplementaryBatchResultResponse>(ValidationError.FromItems(
                [new ValidationErrorItem("deliveryDeadline", SupplementaryRequestValidationCodes.FieldInvalidValue,
                    "Delivery deadline must not be in the past.")]));
        }
        if (command.DeliveryDeadline.Value > loaded.Contract.ExpiryDate)
        {
            return Result.Failure<SupplementaryBatchResultResponse>(ValidationError.FromItems(
                [new ValidationErrorItem("deliveryDeadline", SupplementaryRequestValidationCodes.DeliveryDeadlineExceedsExpiry,
                    "Delivery deadline must not be after the contract expires.")]));
        }
        var totals = SupplementaryReservationCalculator.Calculate(loaded.Item.RequiredQuantity, loaded.AcceptedQuantity,
            loaded.Reservations.Select(r => new SupplementaryReservationSnapshot(r.AdditionalQuantity, r.DeliveredQuantity,
                r.PendingInspectionQuantity, r.DeliveryDeadline, r.IsOpen)).ToArray(), today);
        var available = totals.AvailableQuantity;
        foreach (var recipient in command.Recipients)
        {
            if (recipient.AdditionalQuantity!.Value > available)
            {
                return Result.Failure<SupplementaryBatchResultResponse>(SupplementaryRequestErrors.QuantityExceedsRemaining);
            }
            available -= recipient.AdditionalQuantity.Value;
        }
        var now = clock.GetUtcNow();
        var added = new List<SupplementaryRequest>();
        foreach (var recipient in command.Recipients)
        {
            var result = SupplementaryRequest.Create(command.ItemId, recipient.MemberOrchardId, recipient.AdditionalQuantity!.Value,
                today, command.DeliveryDeadline.Value, loaded.AcceptedQuantity, loaded.Item.RequiredQuantity,
                command.ResponseInformation, command.Notes);
            if (result.IsFailure) { return Result.Failure<SupplementaryBatchResultResponse>(result.Error); }
            // AMENDMENT-v0.8 B3: the orchard accepts or declines within 2 days.
            result.Value.AwaitResponse(today);
            added.Add(result.Value);
        }
        await requests.AddRangeAsync(added, ct);
        await histories.AddRangeAsync(added.Select(r => ChangeHistory.Create("SupplementaryRequest", r.Id, "Create",
            "ContractItemId,MemberOrchardId,AdditionalQuantity,DeliveryDeadline,ResponseInformation,Notes", null,
            JsonSerializer.Serialize(new { r.ContractItemId, r.MemberOrchardId, r.AdditionalQuantity, r.DeliveryDeadline, r.ResponseInformation, r.Notes }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp)), ct);
        await notifications.AddRangeAsync(added.Select(r => Notification.Create(loaded.Owners[r.MemberOrchardId], "SupplementaryRequested",
            "Additional supply has been requested from your orchard. Please respond within 2 days.", now, "SupplementaryRequest", r.Id)).ToArray(), ct);
        return Result.Success(new SupplementaryBatchResultResponse(added.Select(r => new SupplementaryBatchItemResponse(r.Id, r.MemberOrchardId, r.AdditionalQuantity)).ToArray()));
    }
}
