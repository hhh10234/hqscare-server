using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;

public sealed record GetVarietyLifecycleDetailQuery(Guid Id) : IQuery<Result<VarietyLifecycleDetailDto>>;

public sealed class GetVarietyLifecycleDetailQueryValidator : AbstractValidator<GetVarietyLifecycleDetailQuery>
{
    public GetVarietyLifecycleDetailQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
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
        var detail = await queries.GetDetailByIdAsync(currentUser.Id, request.Id, cancellationToken);
        if (detail is null)
        {
            return Result.Failure<VarietyLifecycleDetailDto>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        return Result.Success(detail);
    }
}
