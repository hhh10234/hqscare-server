using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetYieldHistory;

internal sealed class GetYieldHistoryQueryHandler(IYieldHistoryQueries queries, ICurrentUser actor)
    : IRequestHandler<GetYieldHistoryQuery, Result<YieldHistoryResponse>>
{
    public async Task<Result<YieldHistoryResponse>> Handle(GetYieldHistoryQuery query, CancellationToken ct) =>
        await queries.GetAsync(query.Id, actor.Id, ct) is { } history
            ? Result.Success(history)
            : Result.Failure<YieldHistoryResponse>(CropSeasonErrors.NotFound(query.Id));
}
