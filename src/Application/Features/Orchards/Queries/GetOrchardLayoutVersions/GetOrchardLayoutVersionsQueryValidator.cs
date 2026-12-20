using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;

internal sealed class GetOrchardLayoutVersionsQueryValidator : PaginatedQueryValidator<GetOrchardLayoutVersionsQuery>
{
    private const int MaxSourceTypeLength = 50;

    public GetOrchardLayoutVersionsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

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
