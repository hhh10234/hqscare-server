using FluentValidation;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;

public sealed class CreateLocalToolCommandValidator : AbstractValidator<CreateLocalToolCommand>
{
    public CreateLocalToolCommandValidator()
    {
        LocalInventoryItemValidation.AddRules(this, x => x.OrchardId, x => x.ItemName, x => x.StockUnitId);
    }
}
