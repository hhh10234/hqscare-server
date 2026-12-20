using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAdjustments;

internal sealed class GetContractAdjustmentsQueryHandler(IOfferResponseContext context)
    : IRequestHandler<GetContractAdjustmentsQuery, Result<IReadOnlyList<CommitmentAdjustmentDto>>>
{
    public async Task<Result<IReadOnlyList<CommitmentAdjustmentDto>>> Handle(GetContractAdjustmentsQuery query, CancellationToken ct)
    {
        var list = await context.ListContractAdjustmentsAsync(query.OutputContractId, ct);
        return list is null
            ? Result.Failure<IReadOnlyList<CommitmentAdjustmentDto>>(OutputContractErrors.NotFound(query.OutputContractId))
            : Result.Success(list);
    }
}
