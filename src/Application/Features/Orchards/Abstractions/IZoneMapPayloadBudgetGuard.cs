using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards;

public interface IZoneMapPayloadBudgetGuard
{
    Result EnsureWithinBudget(ZoneMapListResponse payload, CancellationToken ct = default);
}
