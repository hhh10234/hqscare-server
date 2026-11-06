using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IZoneMapPayloadBudgetGuard
{
    Result EnsureWithinBudget(ZoneMapListDto payload, CancellationToken ct = default);
}
