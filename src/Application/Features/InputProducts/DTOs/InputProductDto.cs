using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.DTOs;

public sealed record InputProductDto(
    Guid Id,
    string ProductName,
    string Category,
    string PurchasePackage,
    string? Brand,
    string? Manufacturer,
    string? ActiveIngredient,
    MasterDataStatus Status,
    byte[] RowVersion,
    string? RegistrationCode = null,
    VietGapPermittedStatus VietGapPermittedStatus = VietGapPermittedStatus.Permitted,
    int PreHarvestIntervalDays = 0,
    int ReEntryIntervalHours = 0,
    string? UsageRestrictionNote = null);
