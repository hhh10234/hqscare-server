using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.VarietyLifecycles.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.DeleteVarietyLifecycleDraft;

public sealed record DeleteVarietyLifecycleDraftCommand(Guid Id, string RowVersion) : ICommand<Result>;

internal sealed class DeleteVarietyLifecycleDraftCommandValidator : AbstractValidator<DeleteVarietyLifecycleDraftCommand>
{
    public DeleteVarietyLifecycleDraftCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);
    }
}
