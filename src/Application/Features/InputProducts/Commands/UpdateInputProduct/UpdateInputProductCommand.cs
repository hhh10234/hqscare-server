using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;

public sealed record UpdateInputProductCommand(
    Guid Id,
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    byte[] RowVersion,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null,
    IReadOnlyList<UnitLinkRequest>? UnitLinks = null) : ICommand;
