using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Allocations.Queries.PreviewAllocation;

internal sealed class PreviewAllocationQueryHandler(IAllocationPreviewService service)
    : IRequestHandler<PreviewAllocationQuery, Result<AllocationPreviewDto>>
{
    public Task<Result<AllocationPreviewDto>> Handle(PreviewAllocationQuery request, CancellationToken ct) =>
        service.PreviewAsync(request.ContractId, request.Pairs, ct);
}
