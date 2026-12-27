using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Settlements.Contracts;

public sealed record UpdateStatementDeductionsRequest(byte[] RowVersion, IReadOnlyList<Guid> ExcludedInputHandoverLineIds,
    IReadOnlyList<OtherDeductionBody> OtherDeductions);

public sealed record OtherDeductionBody(string Description, decimal? Amount);

public sealed record IssueStatementsRequest(IReadOnlyList<StatementVersionBody> Statements);

public sealed record StatementVersionBody(Guid Id, byte[] RowVersion);

public sealed record CancelStatementRequest(byte[] RowVersion, string? Reason);

public sealed record RespondToStatementRequest(byte[] RowVersion, string? Action, string? Reason);

public sealed record RecordSettlementPaymentRequest(byte[] RowVersion, DateOnly? PaymentDate, SettlementPaymentMethod? Method, string? Reference,
    Guid? ReceiptUploadId = null, string? ReceiptUploadRowVersion = null);
