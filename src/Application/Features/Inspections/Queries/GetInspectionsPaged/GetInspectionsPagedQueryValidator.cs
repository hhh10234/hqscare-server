using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;

public sealed class GetInspectionsPagedQueryValidator : AbstractValidator<GetInspectionsPagedQuery>
{
    public GetInspectionsPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberInvalid)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeInvalid)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, pageNumber) => ((long)pageNumber - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported integer range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

        RuleFor(x => x.Scope)
            .Must(WireEnumParser.IsExactEnumName<InspectionScope>)
            .WithErrorCode(InspectionValidationCodes.ScopeInvalid)
            .WithMessage("Inspection scope filter must be Zone, Row, or Plant.")
            .When(x => x.Scope is not null);

        RuleFor(x => x.Result)
            .Must(WireEnumParser.IsExactEnumName<InspectionOutcome>)
            .WithErrorCode(InspectionValidationCodes.ResultInvalid)
            .WithMessage("Inspection result filter must be NoAbnormality or AbnormalityFound.")
            .When(x => x.Result is not null);

        RuleFor(x => x.FromDate)
            .Must((query, fromDate) => fromDate!.Value <= query.ToDate!.Value)
            .WithErrorCode(InspectionValidationCodes.DateRangeInvalid)
            .WithMessage("From date must be earlier than or equal to to date.")
            .When(x => x.FromDate.HasValue && x.ToDate.HasValue);
    }
}
