using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record RecordMaterialStockReceiptRequest(
    DateTimeOffset? ReceivedAt,
    decimal? PackageQuantity,
    decimal? PackagePrice,
    MovementSourceType? SourceType,
    string? Note,
    byte[] RowVersion);
