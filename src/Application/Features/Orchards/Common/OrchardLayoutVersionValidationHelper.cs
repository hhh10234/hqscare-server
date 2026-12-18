using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Common;

public interface IOrchardLayoutVersionMetadataParameters
{
    Guid OrchardId { get; }
    string VersionName { get; }
    string? Notes { get; }
}

internal static class OrchardLayoutVersionValidationHelper
{
    private const int MaxVersionNameLength = 150;
    private const int MaxNotesLength = 1000;

    public static void AddMetadataRules<T>(AbstractValidator<T> validator)
        where T : IOrchardLayoutVersionMetadataParameters
    {
        validator.RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        validator.RuleFor(x => x.VersionName)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionNameRequired)
            .WithMessage("Version name is required.");

        validator.RuleFor(x => x.VersionName)
            .Must(name => name.Trim().Length <= MaxVersionNameLength)
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionNameTooLong)
            .WithMessage($"Version name must not exceed {MaxVersionNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.VersionName));

        validator.RuleFor(x => x.VersionName)
            .Must(name => name is null || !name.Contains('\uFFFE'))
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionNameInvalidUnicode)
            .WithMessage("Version name must not contain U+FFFE.");

        validator.RuleFor(x => x.Notes)
            .Must(notes => notes!.Trim().Length <= MaxNotesLength)
            .WithErrorCode(OrchardLayoutVersionValidationCodes.NotesTooLong)
            .WithMessage($"Notes must not exceed {MaxNotesLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.Notes));
    }
}
