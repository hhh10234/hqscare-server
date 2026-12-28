using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles;

public interface IVarietyLifecycleQueries
{
    Task<VarietyLifecycleDetailResponse?> GetDetailByIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<Result<VarietyLifecycleDetailResponse>> GetCurrentByVarietyAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid varietyId,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<Result<PaginatedList<VarietyLifecycleSummaryResponse>>> GetPagedSummaryAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? varietyId,
        ProtocolLifecycleStatus? status,
        int pageNumber,
        int pageSize,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<VarietyLifecycleVersionResponse>?> GetVersionsByLifecycleIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default);

    Task<PaginatedList<ProtocolExceptionItemResponse>> GetProtocolExceptionsPagedAsync(
        CarePlanAdjustmentApprovalStatus? approvalStatus,
        Guid? varietyId,
        Guid? memberOrchardId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
