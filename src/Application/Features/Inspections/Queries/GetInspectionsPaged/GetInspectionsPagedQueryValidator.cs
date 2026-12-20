using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.Inspections.Common;
using HQSCare.Application.Features.Inspections.Validation;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;

public sealed class GetInspectionsPagedQueryValidator : PaginatedQueryValidator<GetInspectionsPagedQuery>
{
    public GetInspectionsPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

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
