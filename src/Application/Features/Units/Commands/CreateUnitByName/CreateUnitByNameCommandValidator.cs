using FluentValidation;
using HQSCare.Application.Features.Units.Common;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Application.Features.Units.Commands.CreateUnitByName;

internal sealed class CreateUnitByNameCommandValidator : AbstractValidator<CreateUnitByNameCommand>
{
    public CreateUnitByNameCommandValidator()
    {
        CreateUnitFieldRules.Add(this, x => x.Name, x => x.Description);
        InputProductLinkRules.Add(this, x => x.InputProductLinks);
    }
}
