namespace HQSCare.Application.Common.Models;

public sealed record CorrectionHistoryEntryResponse(Guid Id, DateTimeOffset ChangedAt, string? ChangedByName, string Reason);
