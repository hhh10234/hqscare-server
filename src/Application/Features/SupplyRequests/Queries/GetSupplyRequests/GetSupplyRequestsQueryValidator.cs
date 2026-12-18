using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequests;

public sealed class GetSupplyRequestsQueryValidator : PaginatedQueryValidator<GetSupplyRequestsQuery>
{
    public GetSupplyRequestsQueryValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithErrorCode(SupplyRequestValidationCodes.StatusInvalidValue);
    }
}
