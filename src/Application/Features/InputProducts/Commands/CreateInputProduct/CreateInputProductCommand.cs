using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;

public sealed record CreateInputProductCommand(
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null,
    IReadOnlyList<UnitLinkRequest>? UnitLinks = null) : ICommand<Result<CreateInputProductResponse>>;
