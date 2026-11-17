using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class ConfirmHandoverInputValidator : AbstractValidator<ConfirmHandoverInput>
{
    public ConfirmHandoverInputValidator()
    {
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
        RuleFor(x => x.Lines).NotNull()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesRequired).WithMessage("Lines is required.");
        RuleFor(x => x.Lines).Must(v => v is null || (v.Count >= 1 && v.Count <= 100))
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesOutOfRange).WithMessage("Lines must contain between 1 and 100 entries.");
        RuleFor(x => x.Lines).Must(v => v is null || v.All(i => i is not null) && v.Select(i => i.HandoverLineId).Distinct().Count() == v.Count)
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesDuplicate).WithMessage("Lines must not contain null or duplicate entries.");
        RuleForEach(x => x.Lines).SetValidator(new ConfirmHandoverLineInputValidator()).WithErrorCode(InputCoordinationValidationCodes.InputHandoverLinesInvalidValue);
    }
}
