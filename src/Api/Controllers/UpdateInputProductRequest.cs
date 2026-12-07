using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record UpdateInputProductRequest(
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
    string? UsageRestrictionNote = null);
