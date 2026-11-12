using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class InputCoordinationPageValidator : AbstractValidator<InputCoordinationPage>
{
    public InputCoordinationPageValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange).WithMessage("Page number must be at least 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageSizeOutOfRange).WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.PageNumber).Must((q, n) => n < 1 || q.PageSize < 1 || ((long)n - 1) * q.PageSize <= int.MaxValue)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange).WithMessage("Page offset exceeds the supported range.");
        RuleFor(x => x.SearchTerm).Must(v => v is null || v.Trim().Length <= 100)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSearchTermTooLong).WithMessage("SearchTerm must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignStatusInvalidValue).WithMessage("Status is invalid.");
        RuleFor(x => x.Mode).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignModeInvalidValue).WithMessage("Mode is invalid.");
        RuleFor(x => x.HandoverStatus).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue).WithMessage("HandoverStatus is invalid.");
        RuleFor(x => x.CampaignItemId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired).WithMessage("An optional target identifier must not be empty.");
        RuleFor(x => x.TargetOrchardId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired).WithMessage("An optional target identifier must not be empty.");
        RuleFor(x => x.CampaignId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("An optional target identifier must not be empty.");
    }
}
