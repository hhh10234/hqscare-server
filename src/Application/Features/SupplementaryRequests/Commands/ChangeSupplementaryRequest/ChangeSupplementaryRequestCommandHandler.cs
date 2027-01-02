using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.SupplementaryRequests.Common;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;
using HQSCare.Application.Features.SupplementaryRequests.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplementaryRequests.Commands.ChangeSupplementaryRequest;

internal sealed class ChangeSupplementaryRequestCommandHandler(
    ISupplementaryRequestRepository requests, ISupplementaryRequestContext context,
    IChangeHistoryRepository history, OfferNotifier notifier, ICurrentUser user, TimeProvider clock, IClientIpProvider ip)
    : IRequestHandler<ChangeSupplementaryRequestCommand, Result>
{
    public async Task<Result> Handle(ChangeSupplementaryRequestCommand command, CancellationToken ct)
    {
        var request = await requests.GetForChangeAsync(command.OutputContractId, command.Id, ct);
        if (request?.ContractItem?.OutputContract is not { } contract)
        {
            return Result.Failure(SupplementaryRequestErrors.NotFound(command.Id));
        }
        if (!request.RowVersion.AsSpan().SequenceEqual(command.ExpectedVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure(OutputContract.NotOpenError(contract.Status));
        }
        if (request.Status != SupplementaryRequestStatus.Open)
        {
            return Result.Failure(SupplementaryRequestErrors.AlreadyClosed);
        }

        var before = Snapshot(request);
        var now = clock.GetUtcNow();
        var result = command.Correction is { } correction
            ? await CorrectAsync(request, command.OutputContractId, correction, ct)
            : request.Close(now);
        if (result.IsFailure)
        {
            return result;
        }

        var after = Snapshot(request);
        if (before != after)
        {
            await history.AddAsync(ChangeHistory.Create(nameof(SupplementaryRequest), request.Id, "Update",
                command.Correction is null ? "Status,ClosedAt" : "AdditionalQuantity,DeliveryDeadline,ResponseInformation,Notes,ResponseStatus,ResponseDeadline",
                before, after, reason: command.Reason.Trim(), changedBy: user.Id, actorType: ActorType.User,
                changedAt: now, clientIp: ip.ClientIp), ct);
            await notifier.ToOwnerAsync(request.MemberOrchard?.OwnerId,
                command.Correction is null ? "SupplementaryClosed" : "SupplementaryChanged",
                command.Correction is null ? OfferResponseMessage.SupplementaryClosed
                    : OfferResponseMessage.SupplementaryChanged(request.AdditionalQuantity, request.ContractItem.Unit?.Code ?? string.Empty, request.DeliveryDeadline),
                nameof(SupplementaryRequest), request.Id, now, ct);
        }
        return Result.Success();
    }

    private async Task<Result> CorrectAsync(SupplementaryRequest request, Guid contractId,
        CorrectSupplementaryRequestBody correction, CancellationToken ct)
    {
        if (request.DeliveryLots.Count != 0)
        {
            return Result.Failure(SupplementaryRequestErrors.EditHasDeliveries);
        }
        var today = clock.GetVietnamToday();
        if (correction.DeliveryDeadline < today || correction.DeliveryDeadline < request.RequestDate)
        {
            return Result.Failure(ValidationError.FromItems([
                new ValidationErrorItem("deliveryDeadline", SupplementaryRequestValidationCodes.FieldInvalidValue,
                    "Delivery deadline must not be in the past.")]));
        }

        var loaded = await context.LoadAsync(contractId, request.ContractItemId, [], ct);
        if (loaded is null)
        {
            return Result.Failure(SupplementaryRequestErrors.NotFound(request.Id));
        }
        if (correction.DeliveryDeadline > loaded.Contract.ExpiryDate)
        {
            return Result.Failure(ValidationError.FromItems([
                new ValidationErrorItem("deliveryDeadline", SupplementaryRequestValidationCodes.DeliveryDeadlineExceedsExpiry,
                    "Delivery deadline must not be after the contract expires.")]));
        }
        var totals = SupplementaryReservationCalculator.Calculate(loaded.Item.RequiredQuantity, loaded.AcceptedQuantity,
            loaded.Reservations.Where(row => row.Id != request.Id).Select(row => new SupplementaryReservationSnapshot(
                row.AdditionalQuantity, row.DeliveredQuantity, row.PendingInspectionQuantity, row.DeliveryDeadline, row.IsOpen)).ToArray(), today);
        if (correction.AdditionalQuantity > totals.AvailableQuantity)
        {
            return Result.Failure(SupplementaryRequestErrors.QuantityExceedsRemaining);
        }

        var corrected = request.Correct(correction.AdditionalQuantity, correction.DeliveryDeadline, correction.ResponseInformation, correction.Notes);
        if (corrected.IsSuccess)
        {
            // B5 (AMENDMENT-v0.9 §8): the orchard answered other terms, so it is asked again.
            request.AwaitResponse(today);
        }
        return corrected;
    }

    private static string Snapshot(SupplementaryRequest request) => JsonSerializer.Serialize(new
    {
        request.AdditionalQuantity, request.DeliveryDeadline, request.ResponseInformation, request.Notes,
        request.Status, request.ClosedAt, request.ResponseStatus, request.ResponseDeadline
    });
}
