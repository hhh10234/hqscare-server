namespace HQSCare.Application.Features.SupplementaryRequests.Contracts;

public sealed record CorrectSupplementaryRequestBody(decimal AdditionalQuantity, DateOnly DeliveryDeadline,
    string ResponseInformation, string? Notes, byte[]? ExpectedVersion, string Reason);

public sealed record CloseSupplementaryRequestBody(byte[]? ExpectedVersion, string Reason);
