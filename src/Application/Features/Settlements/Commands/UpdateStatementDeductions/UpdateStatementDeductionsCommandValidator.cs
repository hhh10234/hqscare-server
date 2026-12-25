using FluentValidation;
using HQSCare.Application.Features.Settlements.Validation;

namespace HQSCare.Application.Features.Settlements.Commands.UpdateStatementDeductions;

public sealed class UpdateStatementDeductionsCommandValidator : AbstractValidator<UpdateStatementDeductionsCommand>
{
    private const string Code = SettlementValidationCodes.StatementInvalidValue;
    private const int MaxOthers = 20;

    public UpdateStatementDeductionsCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.StatementId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(Code);
        RuleFor(x => x.ExcludedInputHandoverLineIds).NotNull().WithErrorCode(Code);
        RuleFor(x => x.OtherDeductions).NotNull().WithErrorCode(Code);
        RuleFor(x => x.OtherDeductions).Must(rows => rows is null || rows.Count <= MaxOthers && rows.All(r => r is { Amount: not null }))
            .WithMessage("Each other deduction needs a description and an amount.").WithErrorCode(Code);
    }
}
