using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Settlements.Contracts;

// UC-097, UC-099: what the cooperative sees. HasUnsettledReturns: goods were returned after the statement was issued.
public sealed record SettlementStatementResponse(Guid Id, Guid MemberOrchardId, string OrchardName, SettlementStatementKind Kind,
    SettlementStatementStatus Status, string? StatementNumber, decimal SaleAmount, decimal DeductionAmount, decimal PayableAmount,
    decimal OutstandingBalance, DateTimeOffset? IssuedAt, DateTimeOffset? RespondedAt, string? DisputeReason, DateTimeOffset? CancelledAt,
    string? CancellationReason, DateOnly? PaymentDate, SettlementPaymentMethod? PaymentMethod, string? PaymentReference,
    Guid? PaymentAttachmentId, string? PaymentAttachmentFileName, bool HasUnsettledReturns, IReadOnlyList<SettlementLineResponse> Lines,
    IReadOnlyList<SettlementDeductionResponse> Deductions, byte[] RowVersion);

public sealed record SettlementLineResponse(Guid Id, SettlementLineKind Kind, Guid DeliveryLotId, string LotCode, string ItemName, string? Grade,
    string UnitCode, decimal Quantity, decimal UnitPrice, decimal Amount);

public sealed record SettlementDeductionResponse(Guid Id, SettlementDeductionKind Kind, string Description, decimal? Quantity, decimal? UnitPrice,
    decimal Amount, Guid? InputHandoverLineId, bool IsExcluded);

// UC-098: the orchard's own statement, without buyer data (GBR-26) and without excluded input lines or the cancellation reason.
public sealed record OrchardSettlementStatementResponse(Guid Id, SettlementStatementKind Kind, SettlementStatementStatus Status, string StatementNumber,
    IReadOnlyList<string> RequestCodes, decimal SaleAmount, decimal DeductionAmount, decimal PayableAmount, decimal OutstandingBalance,
    DateTimeOffset IssuedAt, DateTimeOffset? RespondedAt, string? DisputeReason, DateOnly? PaymentDate, SettlementPaymentMethod? PaymentMethod,
    string? PaymentReference, IReadOnlyList<SettlementLineResponse> Lines, IReadOnlyList<SettlementDeductionResponse> Deductions, byte[] RowVersion);

public sealed record SettlementMutationResponse(Guid Id, SettlementStatementStatus Status, string? StatementNumber, decimal PayableAmount);
