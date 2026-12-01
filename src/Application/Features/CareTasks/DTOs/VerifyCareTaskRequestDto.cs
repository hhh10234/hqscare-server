namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record VerifyCareTaskRequestDto(
    IReadOnlyList<ResourceVerificationItemDto>? ResourceVerifications,
    DateOnly? ActualVerifiedDate,
    decimal? TotalLaborCost,
    string RowVersion);
