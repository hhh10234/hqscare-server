using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputCoordination.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputCoordination.Commands.ChangeInputCampaign;

public enum CampaignChange { UpdateDraft, DeleteDraft, CloseRegistration, Cancel }

public sealed record ChangeInputCampaignCommand(Guid Id, byte[]? ExpectedVersion, CampaignChange Change,
    string? Reason = null, CreateCampaignInput? Campaign = null)
    : ICommand<Result>, IInputCoordinationCommand
{
    public Guid? CampaignId => Id;
    public Guid? HandoverId => null;
}

internal sealed class ChangeInputCampaignCommandValidator : AbstractValidator<ChangeInputCampaignCommand>
{
    public ChangeInputCampaignCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(InputCoordinationValidationCodes.InputCampaignIdRequired);
        RuleFor(x => x.ExpectedVersion).Must(version => version is { Length: 8 })
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignExpectedVersionInvalidFormat);
        When(x => x.Change is CampaignChange.CloseRegistration or CampaignChange.Cancel, () =>
            RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(InputCoordinationValidationCodes.InputCampaignReasonRequired)
            .Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignReasonRequired));
        RuleFor(x => x.Campaign).NotNull().WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameRequired)
            .When(x => x.Change == CampaignChange.UpdateDraft);
        When(x => x.Change == CampaignChange.UpdateDraft && x.Campaign is not null, () =>
            RuleFor(x => new CreateInputCampaignCommand(x.Campaign!)).SetValidator(new CreateInputCampaignCommandValidator())
                .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignNameRequired)
                .OverridePropertyName(string.Empty));
    }
}
