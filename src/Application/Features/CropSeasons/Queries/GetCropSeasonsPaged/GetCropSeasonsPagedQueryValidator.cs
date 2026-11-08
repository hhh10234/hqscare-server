using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

public sealed class GetCropSeasonsPagedQueryValidator : AbstractValidator<GetCropSeasonsPagedQuery>
{
    public GetCropSeasonsPagedQueryValidator()
    {
        RuleFor(x => x.MemberOrchardId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier cannot be empty.");

        RuleFor(x => x.ZoneId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier cannot be empty.");

        RuleFor(x => x.VarietyId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier cannot be empty.");

        RuleFor(x => x.Status)
            .Must(status => string.IsNullOrWhiteSpace(status) ||
                            string.Equals(status.Trim(), nameof(CropSeasonStatus.Active), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(status.Trim(), nameof(CropSeasonStatus.Closed), StringComparison.OrdinalIgnoreCase))
            .WithErrorCode(CropSeasonValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Closed.")
            .When(x => !string.IsNullOrWhiteSpace(x.Status));

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);
    }
}
