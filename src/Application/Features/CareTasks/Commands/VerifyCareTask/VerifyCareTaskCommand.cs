using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;

public sealed record VerifyCareTaskCommand(
    Guid Id,
    IReadOnlyList<ResourceVerificationItemDto>? ResourceVerifications,
    DateOnly? ActualVerifiedDate,
    decimal? TotalLaborCost,
    string RowVersion
) : ICommand<Result<CareTaskActionResponseDto>>;
