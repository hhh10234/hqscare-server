using FluentValidation;
using HQSCare.Application.Features.Settlements.Validation;

namespace HQSCare.Application.Features.Settlements.Commands.IssueStatements;

public sealed class IssueStatementsCommandValidator : AbstractValidator<IssueStatementsCommand>
{
    private const string Code = SettlementValidationCodes.StatementInvalidValue;

    public IssueStatementsCommandValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.Statements).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.Statements).Must(rows => rows is null || rows.All(r => r is { RowVersion.Length: 8 } && r.Id != Guid.Empty) &&
                rows.Select(r => r.Id).Distinct().Count() == rows.Count)
            .WithMessage("Each statement needs a distinct identifier and its row version.").WithErrorCode(Code);
    }
}
