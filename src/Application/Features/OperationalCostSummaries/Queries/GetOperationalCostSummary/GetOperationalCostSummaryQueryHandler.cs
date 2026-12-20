using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;

internal sealed class GetOperationalCostSummaryQueryHandler(
    IOrchardQueries orchardQueries,
    IOperationalCostSummaryQueries costSummaryQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOperationalCostSummaryQuery, Result<OperationalCostSummaryResponse>>
{
    public async Task<Result<OperationalCostSummaryResponse>> Handle(
        GetOperationalCostSummaryQuery request,
        CancellationToken ct)
    {
        var scope = request.Scope ?? throw new InvalidOperationException("Scope must be validated before handling.");
        var fromDate = request.FromDate ?? throw new InvalidOperationException("FromDate must be validated before handling.");
        var toDate = request.ToDate ?? throw new InvalidOperationException("ToDate must be validated before handling.");

        // Operational expenses are private to the orchard owner (GBR-102); 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<OperationalCostSummaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (request.TargetId is { } targetId)
        {
            switch (scope)
            {
                case CostSummaryScope.Task:
                    if (!await costSummaryQueries.CareTaskBelongsToOrchardAsync(request.OrchardId, targetId, ct))
                    {
                        return Result.Failure<OperationalCostSummaryResponse>(CareTaskErrors.NotFound(targetId));
                    }
                    break;

                case CostSummaryScope.Zone:
                    if (!await orchardQueries.ZoneBelongsToOrchardAsync(request.OrchardId, targetId, ct))
                    {
                        return Result.Failure<OperationalCostSummaryResponse>(ZoneErrors.NotFound(targetId));
                    }
                    break;

                case CostSummaryScope.CropSeason:
                    if (!await costSummaryQueries.CropSeasonBelongsToOrchardAsync(request.OrchardId, targetId, ct))
                    {
                        return Result.Failure<OperationalCostSummaryResponse>(CropSeasonErrors.NotFound(targetId));
                    }
                    break;

                default:
                    throw new InvalidOperationException("Unsupported cost summary scope.");
            }
        }

        var summary = await costSummaryQueries.GetAsync(
            request.OrchardId,
            scope,
            fromDate,
            toDate,
            request.TargetId,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(summary);
    }
}
