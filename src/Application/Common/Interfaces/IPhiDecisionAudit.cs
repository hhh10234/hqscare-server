using HQSCare.Domain.Entities;

namespace HQSCare.Application.Common.Interfaces;

public interface IPhiDecisionAudit
{
    Task RecordDenialAsync(ChangeHistory history, CancellationToken ct);
}
