namespace HQSCare.Application.Features.InventoryItems.Contracts;

public sealed record CorrectMaterialReceiptPriceRequest(decimal PackagePrice, string Reason, byte[] RowVersion);
