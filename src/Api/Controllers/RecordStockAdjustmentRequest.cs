using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record RecordStockAdjustmentRequest(
    decimal? PhysicalQuantity,
    StockAdjustmentReason? Reason,
    string? Note,
    byte[] RowVersion);
