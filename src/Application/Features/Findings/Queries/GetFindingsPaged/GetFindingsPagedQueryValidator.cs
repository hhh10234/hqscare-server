using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.Inspections.Common;
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;

public sealed class GetFindingsPagedQueryValidator : PaginatedQueryValidator<GetFindingsPagedQuery>
{
    public GetFindingsPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be empty.");

        RuleFor(x => x.Status)
            .Cascade(CascadeMode.Stop)
            .Must(raw => FindingStatusListParser.TryParseList(raw, out _))
            .WithErrorCode(FindingValidationCodes.StatusInvalid)
            .WithMessage("Finding status filter contains an invalid value.")
            .Must((query, raw) =>
                query.IsUnresolved != true ||
                !FindingStatusListParser.TryParseList(raw, out var statuses) ||
                !statuses.Any(status => status is FindingStatus.Resolved or FindingStatus.Cancelled))
            .WithErrorCode(FindingValidationCodes.StatusFilterConflicting)
            .WithMessage("Status filter cannot include Resolved or Cancelled when isUnresolved is true.")
            .When(x => x.Status is not null);

        RuleFor(x => x.AffectedScope)
            .Must(WireEnumParser.IsExactEnumName<InspectionScope>)
            .WithErrorCode(FindingValidationCodes.ScopeInvalid)
            .WithMessage("Affected scope filter must be Zone, Row, or Plant.")
            .When(x => x.AffectedScope is not null);

        RuleFor(x => x.FromDate)
            .Must((query, fromDate) => fromDate!.Value <= query.ToDate!.Value)
            .WithErrorCode(FindingValidationCodes.DateRangeInvalid)
            .WithMessage("From date must be earlier than or equal to to date.")
            .When(x => x.FromDate.HasValue && x.ToDate.HasValue);
    }
}

internal static class FindingStatusListParser
{
    public static bool TryParseList(string? raw, out List<FindingStatus> parsed)
    {
        parsed = [];
        if (raw is null)
        {
            return true;
        }

        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        var tokens = raw.Split(',');
        foreach (var token in tokens)
        {
            if (!WireEnumParser.TryParseExact<FindingStatus>(token, out var status))
            {
                parsed = [];
                return false;
            }

            if (!parsed.Contains(status))
            {
                parsed.Add(status);
            }
        }

        return parsed.Count > 0;
    }
}
