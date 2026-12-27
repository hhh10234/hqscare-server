using FluentValidation;
using HQSCare.Application.Features.Operations.Validation;

namespace HQSCare.Application.Features.Operations.Commands.RecordSeasonOperation;

public sealed class RecordSeasonOperationCommandValidator : AbstractValidator<RecordSeasonOperationCommand>
{
    public RecordSeasonOperationCommandValidator()
    {
        RuleFor(c => c.CropSeasonId).NotEmpty().WithErrorCode(OperationValidationCodes.Invalid);
        RuleFor(c => c.Input).NotNull().WithErrorCode(OperationValidationCodes.Invalid);
        RuleFor(c => c.Input).Must(x => x is not null && x.RequestId != Guid.Empty
            && !string.IsNullOrWhiteSpace(x.Kind) && x.Kind.Length <= 32
            && !string.IsNullOrWhiteSpace(x.Reference) && x.Reference.Length <= 500
            && x.Scope is not { Length: > 80 } && x.Version is not { Length: > 100 }
            && x.Code is not { Length: > 100 } && x.Detail is not { Length: > 500 }
            && x.GroupCode is not { Length: > 100 } && x.Severity is not { Length: > 32 }
            && x.Dates is not { Count: > 2000 } && (x.Dates is null || x.Dates.All(d => d is not null && d.ActionId != Guid.Empty))
            && x.Clauses is not { Count: > 1000 } && (x.Clauses is null || x.Clauses.All(c => c is not null &&
                !string.IsNullOrWhiteSpace(c.Code) && c.Code.Length <= 100 && !string.IsNullOrWhiteSpace(c.Clause) && c.Clause.Length <= 500))
            && x.Revision is not { Length: > 128 } && x.Choices is not { Count: > 2000 }
            && (x.Choices is null || x.Choices.All(t => t is not null && t.TaskId != Guid.Empty
                && t.CancellationReason is not { Length: > 500 })))
            .WithErrorCode(OperationValidationCodes.Invalid);
    }
}
