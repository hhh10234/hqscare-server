using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Settlements.Commands.RecordSettlementPayment;

// UC-099: records a payment made outside the system and the orchard's revenue.
public sealed record RecordSettlementPaymentCommand(Guid OutputContractId, Guid StatementId, byte[] RowVersion, DateOnly? PaymentDate,
    SettlementPaymentMethod? Method, string? Reference, Guid? ReceiptUploadId, string? ReceiptUploadRowVersion)
    : ICommand<Result<SettlementMutationResponse>>, IContractMutationCommand;
