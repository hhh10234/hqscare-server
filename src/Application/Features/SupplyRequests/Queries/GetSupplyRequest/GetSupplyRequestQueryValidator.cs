using FluentValidation;
using HQSCare.Application.Features.SupplyRequests.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequest;

public sealed class GetSupplyRequestQueryValidator : AbstractValidator<GetSupplyRequestQuery>
{
    public GetSupplyRequestQueryValidator() => RuleFor(x => x.Id).NotEmpty().WithErrorCode(SupplyRequestValidationCodes.IdRequired);
}
