using FluentValidation;
using HQSCare.Application.Features.Units.Common;

namespace HQSCare.Application.Features.Units.Commands.CreateUnitByName;

internal sealed class CreateUnitByNameCommandValidator : AbstractValidator<CreateUnitByNameCommand>
{
    public CreateUnitByNameCommandValidator()
    {
        CreateUnitFieldRules.Add(this, x => x.Name, x => x.Description);
    }
}
