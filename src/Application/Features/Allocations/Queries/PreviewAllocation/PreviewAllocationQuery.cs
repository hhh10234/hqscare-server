using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Allocations.Queries.PreviewAllocation;

public sealed record PreviewAllocationQuery(Guid ContractId, IReadOnlyList<AllocationPair> Pairs) : IRequest<Result<AllocationPreviewDto>>;
