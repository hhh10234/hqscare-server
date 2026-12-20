using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Application.Features.Allocations.Queries.PreviewAllocation;

public sealed record PreviewAllocationQuery(Guid ContractId, IReadOnlyList<AllocationPair> Pairs) : IRequest<Result<AllocationPreviewResponse>>;
