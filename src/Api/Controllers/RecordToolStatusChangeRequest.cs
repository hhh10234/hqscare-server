using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record RecordToolStatusChangeRequest(
    int? Quantity,
    ToolStatusTransitionPool? FromStatus,
    ToolStatusTransitionPool? ToStatus,
    string? Note,
    byte[] RowVersion);
