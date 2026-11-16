namespace HQSCare.Api.Controllers;

public sealed record RecordToolPurchaseRequest(
    DateTimeOffset? PurchasedAt,
    int? Quantity,
    decimal? Amount,
    string? Note,
    byte[] RowVersion);
