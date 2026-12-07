using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;

public sealed record GetVarietyLifecycleByVarietyQuery(Guid VarietyId, Guid? OrchardId = null) : IQuery<Result<VarietyLifecycleDetailDto>>;

public sealed class GetVarietyLifecycleByVarietyQueryValidator : AbstractValidator<GetVarietyLifecycleByVarietyQuery>
{
    public GetVarietyLifecycleByVarietyQueryValidator()
    {
        RuleFor(x => x.VarietyId).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        When(x => x.OrchardId.HasValue, () =>
        {
            RuleFor(x => x.OrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}

internal sealed class GetVarietyLifecycleByVarietyQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleByVarietyQuery, Result<VarietyLifecycleDetailDto>>
{
    public async Task<Result<VarietyLifecycleDetailDto>> Handle(
        GetVarietyLifecycleByVarietyQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var detail = await queries.GetCurrentByVarietyAsync(
            currentUser.Id,
            isCoopRep,
            request.VarietyId,
            request.OrchardId,
            cancellationToken);

        if (detail is null)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(VarietyLifecycleErrors.NotFound(request.VarietyId));
        }

        return Result.Success(detail);
    }
}
