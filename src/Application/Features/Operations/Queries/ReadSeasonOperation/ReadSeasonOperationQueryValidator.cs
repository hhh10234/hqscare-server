using FluentValidation;
using HQSCare.Application.Features.Operations.Validation;

namespace HQSCare.Application.Features.Operations.Queries.ReadSeasonOperation;

public sealed class ReadSeasonOperationQueryValidator : AbstractValidator<ReadSeasonOperationQuery>
{
    public ReadSeasonOperationQueryValidator()
    {
        RuleFor(c => c.CropSeasonId).NotEmpty().WithErrorCode(OperationValidationCodes.Invalid);
    }
}
