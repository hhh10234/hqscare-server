using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionById;

internal sealed class GetInspectionByIdQueryHandler(
    IOrchardQueries orchardQueries,
    IInspectionQueries inspectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInspectionByIdQuery, Result<InspectionDetailResponse>>
{
    public async Task<Result<InspectionDetailResponse>> Handle(
        GetInspectionByIdQuery request,
        CancellationToken cancellationToken)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<InspectionDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var detail = await inspectionQueries.GetByIdAsync(request.OrchardId, request.InspectionId, cancellationToken);
        if (detail is null)
        {
            return Result.Failure<InspectionDetailResponse>(InspectionResultErrors.NotFound(request.InspectionId));
        }

        return Result.Success(detail);
    }
}
