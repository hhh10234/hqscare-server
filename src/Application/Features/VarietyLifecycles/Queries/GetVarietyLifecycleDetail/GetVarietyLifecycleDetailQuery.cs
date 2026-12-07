using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;

public sealed record GetVarietyLifecycleDetailQuery(Guid Id, Guid? OrchardId = null) : IQuery<Result<VarietyLifecycleDetailDto>>;

public sealed class GetVarietyLifecycleDetailQueryValidator : AbstractValidator<GetVarietyLifecycleDetailQuery>
{
    public GetVarietyLifecycleDetailQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        When(x => x.OrchardId.HasValue, () =>
        {
            RuleFor(x => x.OrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}

internal sealed class GetVarietyLifecycleDetailQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleDetailQuery, Result<VarietyLifecycleDetailDto>>
{
    public async Task<Result<VarietyLifecycleDetailDto>> Handle(
        GetVarietyLifecycleDetailQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var detail = await queries.GetDetailByIdAsync(
            currentUser.Id,
            isCoopRep,
            request.Id,
            request.OrchardId,
            cancellationToken);

        if (detail is null)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        return Result.Success(detail);
    }
}
