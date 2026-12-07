using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;

public sealed record GetVarietyLifecycleVersionsQuery(Guid Id) : IQuery<Result<IReadOnlyList<VarietyLifecycleVersionDto>>>;

public sealed class GetVarietyLifecycleVersionsQueryValidator : AbstractValidator<GetVarietyLifecycleVersionsQuery>
{
    public GetVarietyLifecycleVersionsQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
    }
}

internal sealed class GetVarietyLifecycleVersionsQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleVersionsQuery, Result<IReadOnlyList<VarietyLifecycleVersionDto>>>
{
    public async Task<Result<IReadOnlyList<VarietyLifecycleVersionDto>>> Handle(
        GetVarietyLifecycleVersionsQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var versions = await queries.GetVersionsByLifecycleIdAsync(
            currentUser.Id,
            isCoopRep,
            request.Id,
            cancellationToken);

        if (versions is null)
        {
            return Result.Failure<IReadOnlyList<VarietyLifecycleVersionDto>>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        return Result.Success(versions);
    }
}
