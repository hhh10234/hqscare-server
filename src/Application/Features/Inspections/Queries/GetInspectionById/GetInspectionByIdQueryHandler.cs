using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Inspections.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionById;

internal sealed class GetInspectionByIdQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IInspectionQueries inspectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInspectionByIdQuery, Result<InspectionDetailDto>>
{
    public async Task<Result<InspectionDetailDto>> Handle(
        GetInspectionByIdQuery request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<InspectionDetailDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var detail = await inspectionQueries.GetByIdAsync(orchard.Id, request.InspectionId, cancellationToken);
        if (detail is null)
        {
            return Result.Failure<InspectionDetailDto>(InspectionResultErrors.NotFound(request.InspectionId));
        }

        return Result.Success(detail);
    }
}
