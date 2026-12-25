using FluentValidation;
using HQSCare.Application.Features.Settlements.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Settlements.Commands.RecordSettlementPayment;

public sealed class RecordSettlementPaymentCommandValidator : AbstractValidator<RecordSettlementPaymentCommand>
{
    private const string Code = SettlementValidationCodes.PaymentInvalidValue;

    public RecordSettlementPaymentCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.StatementId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(Code);
        RuleFor(x => x.PaymentDate).NotNull().WithErrorCode(Code);
        RuleFor(x => x.Method).NotNull().WithErrorCode(Code);
        RuleFor(x => x.Method).IsInEnum().WithErrorCode(Code);
        RuleFor(x => x.Reference).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.Reference).MaximumLength(SettlementStatement.MaxReferenceLength).WithErrorCode(Code);
        RuleFor(x => x.ReceiptUploadId).Must((x, id) => id is null ? x.ReceiptUploadRowVersion is null : id != Guid.Empty && !string.IsNullOrEmpty(x.ReceiptUploadRowVersion))
            .WithMessage("A receipt upload needs its row version.").WithErrorCode(Code);
    }
}
