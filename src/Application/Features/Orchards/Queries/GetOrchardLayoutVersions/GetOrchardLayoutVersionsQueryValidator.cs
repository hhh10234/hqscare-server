using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;

internal sealed class GetOrchardLayoutVersionsQueryValidator : AbstractValidator<GetOrchardLayoutVersionsQuery>
{
    private const int MaxSourceTypeLength = 50;

    public GetOrchardLayoutVersionsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be greater than or equal to 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, pageNumber) => ((long)pageNumber - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number and page size combination causes offset overflow.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

        RuleFor(x => x.CropSeasonId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue)
            .WithMessage("Crop season identifier cannot be an empty GUID.")
            .When(x => x.CropSeasonId.HasValue);

        RuleFor(x => x.SourceType)
            .Must(s => !string.IsNullOrWhiteSpace(s) && s.Trim().Length <= MaxSourceTypeLength && !s.Contains('\uFFFE'))
            .WithErrorCode(OrchardLayoutVersionValidationCodes.SourceTypeInvalidValue)
            .WithMessage("Source type filter is invalid.")
            .When(x => x.SourceType is not null);
    }
}
