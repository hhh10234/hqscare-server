using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.Settlements.Common;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Commands.RecordSettlementPayment;

internal sealed class RecordSettlementPaymentCommandHandler(ISettlementContext context, IContractUploadClaims claims, OfferNotifier notifier,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RecordSettlementPaymentCommand, Result<SettlementMutationResponse>>
{
    public async Task<Result<SettlementMutationResponse>> Handle(RecordSettlementPaymentCommand command, CancellationToken ct)
    {
        var statement = (await context.GetStatementsAsync(command.OutputContractId, ct)).SingleOrDefault(s => s.Id == command.StatementId);
        if (statement is null)
        {
            return Result.Failure<SettlementMutationResponse>(SettlementStatementErrors.NotFound(command.StatementId));
        }
        if (!statement.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SettlementMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        if (statement.Status == SettlementStatementStatus.Confirmed &&
            (await context.GetReturnLinesAsync(command.OutputContractId, statement.MemberOrchardId, null, ct)).Count > 0)
        {
            return Result.Failure<SettlementMutationResponse>(SettlementStatementErrors.ReturnNotSettled);
        }
        var now = clock.GetUtcNow();
        var paid = statement.RecordPayment(command.PaymentDate!.Value, command.Method!.Value, command.Reference,
            statement.IssuedAt?.ToVietnamDate() ?? default, clock.GetVietnamToday(), now);
        if (paid.IsFailure)
        {
            return Result.Failure<SettlementMutationResponse>(paid.Error);
        }
        if (command.ReceiptUploadId is { } uploadId)
        {
            var claimed = await claims.StageClaimsAsync(command.OutputContractId, ContractDocumentPurpose.SettlementPayment, [uploadId],
                new Dictionary<string, string> { [uploadId.ToString("D")] = command.ReceiptUploadRowVersion! }, ct,
                new AttachmentOwner(SettlementMessage.EntityType, statement.Id));
            if (claimed.IsFailure)
            {
                return Result.Failure<SettlementMutationResponse>(claimed.Error);
            }
        }

        // GBR-152: one revenue transaction per crop season, written once because a paid statement never changes again.
        var seasonsByLot = await context.GetSeasonsByLotAsync(statement.Lines.Select(l => l.DeliveryLotId).Distinct().ToArray(), ct);
        var seasons = seasonsByLot.Values.DistinctBy(s => s.Id).ToDictionary(s => s.Id);
        await context.AddRevenueAsync(statement.RevenueBySeason(seasonsByLot.ToDictionary(s => s.Key, s => s.Value.Id))
            .Select(r => RevenueTransaction.FromSettlement(seasons[r.CropSeasonId], r.Amount, command.PaymentDate.Value, statement.StatementNumber!))
            .ToArray(), ct);

        await histories.AddAsync(ChangeHistory.Create(SettlementMessage.EntityType, statement.Id, "Update",
            "Status,PaymentDate,PaymentMethod,PaymentReference,PaidAt", JsonSerializer.Serialize(new { Status = SettlementStatementStatus.Confirmed }),
            JsonSerializer.Serialize(new { statement.Status, statement.PaymentDate, statement.PaymentMethod, statement.PaymentReference,
                statement.PaidAt, statement.PayableAmount }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        var owners = await context.GetOwnersAsync([statement.MemberOrchardId], ct);
        await notifier.ToOwnerAsync(owners.GetValueOrDefault(statement.MemberOrchardId), "SettlementPaymentRecorded",
            SettlementMessage.Paid(statement.StatementNumber!, statement.PayableAmount), SettlementMessage.EntityType, statement.Id, now, ct);
        return Result.Success(new SettlementMutationResponse(statement.Id, statement.Status, statement.StatementNumber, statement.PayableAmount));
    }
}
