using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Settlements.Queries.GetOrchardStatements;

public sealed class GetOrchardStatementsQueryValidator : PaginatedQueryValidator<GetOrchardStatementsQuery>
{
    public GetOrchardStatementsQueryValidator() => RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
}
