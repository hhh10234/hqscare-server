using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles;

public interface IVarietyLifecycleQueries
{
    Task<VarietyLifecycleDetailDto?> GetDetailByIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<VarietyLifecycleDetailDto?> GetCurrentByVarietyAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid varietyId,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<PaginatedList<VarietyLifecycleSummaryDto>> GetPagedSummaryAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? varietyId,
        ProtocolLifecycleStatus? status,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<IReadOnlyList<VarietyLifecycleVersionDto>?> GetVersionsByLifecycleIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        CancellationToken ct = default);

    Task<PaginatedList<ProtocolExceptionItemDto>> GetProtocolExceptionsPagedAsync(
        CarePlanAdjustmentApprovalStatus? approvalStatus,
        Guid? varietyId,
        Guid? memberOrchardId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
