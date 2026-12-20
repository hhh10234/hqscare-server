using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Application.Features.Allocations.Queries.PreviewAllocation;

internal sealed class PreviewAllocationQueryHandler(IAllocationPreviewService service)
    : IRequestHandler<PreviewAllocationQuery, Result<AllocationPreviewResponse>>
{
    public Task<Result<AllocationPreviewResponse>> Handle(PreviewAllocationQuery request, CancellationToken ct) =>
        service.PreviewAsync(request.ContractId, request.Pairs, ct);
}
