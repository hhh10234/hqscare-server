using FluentValidation;
using HQSCare.Application.Features.Settlements.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Settlements.Commands.CancelStatement;

public sealed class CancelStatementCommandValidator : AbstractValidator<CancelStatementCommand>
{
    private const string Code = SettlementValidationCodes.StatementInvalidValue;

    public CancelStatementCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.StatementId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(Code);
        RuleFor(x => x.Reason).MaximumLength(SettlementStatement.MaxReasonLength).WithErrorCode(Code);
    }
}
