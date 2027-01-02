using FluentValidation;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;

public sealed class GetOrchardMapQueryValidator : AbstractValidator<GetOrchardMapQuery>
{
    public GetOrchardMapQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEqual(Guid.Empty)
                .WithErrorCode(OrchardMapValidationCodes.OrchardIdInvalidValue)
                .WithMessage("Orchard ID must not be empty when provided.");

        RuleForEach(x => x.Layers)
            .IsInEnum()
                .WithErrorCode(OrchardMapValidationCodes.LayersInvalidValue)
                .WithMessage("Layer must be one of Boundary, Zones, Rows, Positions.");

        RuleFor(x => x.MinLongitude)
            .NotNull()
                .WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired)
                .WithMessage("Minimum longitude is required when an area of interest is provided.")
            .When(HasAnyAreaBound);

        RuleFor(x => x.MinLatitude)
            .NotNull()
                .WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired)
                .WithMessage("Minimum latitude is required when an area of interest is provided.")
            .When(HasAnyAreaBound);

        RuleFor(x => x.MaxLongitude)
            .NotNull()
                .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired)
                .WithMessage("Maximum longitude is required when an area of interest is provided.")
            .When(HasAnyAreaBound);

        RuleFor(x => x.MaxLatitude)
            .NotNull()
                .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired)
                .WithMessage("Maximum latitude is required when an area of interest is provided.")
            .When(HasAnyAreaBound);

        RuleFor(x => x.MinLongitude)
            .InclusiveBetween(-180d, 180d)
                .WithErrorCode(OrchardMapValidationCodes.MinLongitudeOutOfRange)
                .WithMessage("Minimum longitude must be between -180 and 180.");

        RuleFor(x => x.MaxLongitude)
            .InclusiveBetween(-180d, 180d)
                .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange)
                .WithMessage("Maximum longitude must be between -180 and 180.");

        RuleFor(x => x.MinLatitude)
            .InclusiveBetween(-90d, 90d)
                .WithErrorCode(OrchardMapValidationCodes.MinLatitudeOutOfRange)
                .WithMessage("Minimum latitude must be between -90 and 90.");

        RuleFor(x => x.MaxLatitude)
            .InclusiveBetween(-90d, 90d)
                .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange)
                .WithMessage("Maximum latitude must be between -90 and 90.");

        RuleFor(x => x.MaxLongitude)
            .Must((query, maxLongitude) => maxLongitude > query.MinLongitude)
                .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange)
                .WithMessage("Maximum longitude must be greater than minimum longitude.")
            .When(x => x.MinLongitude.HasValue && x.MaxLongitude.HasValue);

        RuleFor(x => x.MaxLatitude)
            .Must((query, maxLatitude) => maxLatitude > query.MinLatitude)
                .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange)
                .WithMessage("Maximum latitude must be greater than minimum latitude.")
            .When(x => x.MinLatitude.HasValue && x.MaxLatitude.HasValue);
    }

    private static bool HasAnyAreaBound(GetOrchardMapQuery query) =>
        query.MinLongitude.HasValue ||
        query.MinLatitude.HasValue ||
        query.MaxLongitude.HasValue ||
        query.MaxLatitude.HasValue;
}

