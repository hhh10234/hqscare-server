using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;

public sealed record VerifyCareTaskCommand(
    Guid Id,
    IReadOnlyList<ResourceVerificationItem>? ResourceVerifications,
    DateOnly? ActualVerifiedDate,
    decimal? TotalLaborCost,
    string RowVersion
) : ICommand<Result<CareTaskActionResponse>>;
