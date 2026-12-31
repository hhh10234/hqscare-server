using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

public sealed class GetCropSeasonsPagedQueryValidator : PaginatedQueryValidator<GetCropSeasonsPagedQuery>
{
    public GetCropSeasonsPagedQueryValidator(ICurrentUser? actor = null)
    {
        RuleFor(x => x.MemberOrchardId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier is required.")
            .When(_ => !SeasonAuthority.CanManage(actor), ApplyConditionTo.CurrentValidator)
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
                            string.Equals(status.Trim(), nameof(CropSeasonStatus.Closed), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(status.Trim(), nameof(CropSeasonStatus.Cancelled), StringComparison.OrdinalIgnoreCase))
            .WithErrorCode(CropSeasonValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active, Closed or Cancelled.")
            .When(x => !string.IsNullOrWhiteSpace(x.Status));
    }
}
