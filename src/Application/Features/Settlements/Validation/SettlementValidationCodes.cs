using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Validation;

public static class SettlementValidationCodes
{
    [ValidationCodeMetadata(Description = "The settlement statement input is invalid.", Conditions = "Missing identifier, list, action or row version, an action other than Confirm or Dispute, text above its limit, or a repeated statement.",
        Distinctions = "Amounts, reasons and statuses use the SettlementStatement business errors.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatementInvalidValue = "SettlementStatement.Input.InvalidValue";
    [ValidationCodeMetadata(Description = "The settlement payment input is invalid.", Conditions = "Missing identifier, date, method, reference or row version, or a receipt upload without its row version.",
        Distinctions = "Date limits use SettlementStatement.PaymentInvalid.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PaymentInvalidValue = "SettlementStatement.Payment.InvalidValue";
}
