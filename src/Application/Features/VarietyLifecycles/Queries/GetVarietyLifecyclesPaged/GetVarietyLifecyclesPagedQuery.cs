using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;

public sealed record GetVarietyLifecyclesPagedQuery(
    Guid? VarietyId,
    int PageNumber = 1,
    int PageSize = 20,
    ProtocolLifecycleStatus? Status = null) : IQuery<Result<PaginatedList<VarietyLifecycleSummaryDto>>>;

public sealed class GetVarietyLifecyclesPagedQueryValidator : AbstractValidator<GetVarietyLifecyclesPagedQuery>
{
    public GetVarietyLifecyclesPagedQueryValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}

internal sealed class GetVarietyLifecyclesPagedQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecyclesPagedQuery, Result<PaginatedList<VarietyLifecycleSummaryDto>>>
{
    public async Task<Result<PaginatedList<VarietyLifecycleSummaryDto>>> Handle(
        GetVarietyLifecyclesPagedQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var result = await queries.GetPagedSummaryAsync(
            currentUser.Id,
            isCoopRep,
            request.VarietyId,
            request.Status,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
