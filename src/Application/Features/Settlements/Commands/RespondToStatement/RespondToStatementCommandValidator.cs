using FluentValidation;
using HQSCare.Application.Features.Settlements.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Settlements.Commands.RespondToStatement;

public sealed class RespondToStatementCommandValidator : AbstractValidator<RespondToStatementCommand>
{
    private const string Code = SettlementValidationCodes.StatementInvalidValue;

    public RespondToStatementCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.StatementId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(Code);
        RuleFor(x => x.Action).Must(a => a is RespondToStatementCommand.ConfirmAction or RespondToStatementCommand.DisputeAction).WithErrorCode(Code);
        RuleFor(x => x.Reason).MaximumLength(SettlementStatement.MaxReasonLength).WithErrorCode(Code);
    }
}
