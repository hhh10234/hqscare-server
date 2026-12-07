using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence;

public sealed record GetPhiEvidenceQuery(Guid CropSeasonId, Guid EvidenceId) : IQuery<Result<PhiEvidenceDetailDto>>;

public sealed record ListPhiEvidenceQuery(Guid CropSeasonId, int PageNumber, int PageSize)
    : IQuery<Result<PaginatedList<PhiEvidenceItemDto>>>;

internal sealed class GetPhiEvidenceQueryValidator : AbstractValidator<GetPhiEvidenceQuery>
{
    public GetPhiEvidenceQueryValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
    }
}

internal sealed class ListPhiEvidenceQueryValidator : AbstractValidator<ListPhiEvidenceQuery>
{
    public ListPhiEvidenceQueryValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        RuleFor(x => x.PageNumber)
            .Must((request, number) => number >= 1 && ((long)number - 1) * request.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }
}

internal sealed class PhiEvidenceQueryHandler(IPhiEvidenceQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetPhiEvidenceQuery, Result<PhiEvidenceDetailDto>>,
      IRequestHandler<ListPhiEvidenceQuery, Result<PaginatedList<PhiEvidenceItemDto>>>
{
    public async Task<Result<PhiEvidenceDetailDto>> Handle(GetPhiEvidenceQuery request, CancellationToken ct)
    {
        if (await FindAuthorizedScopeAsync(request.CropSeasonId, ct) is null)
        {
            return Result.Failure<PhiEvidenceDetailDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var evidence = await queries.GetDetailAsync(request.CropSeasonId, request.EvidenceId, ct);
        return evidence is null
            ? Result.Failure<PhiEvidenceDetailDto>(PhiEvidenceErrors.NotFound(request.EvidenceId))
            : Result.Success(evidence);
    }

    public async Task<Result<PaginatedList<PhiEvidenceItemDto>>> Handle(ListPhiEvidenceQuery request, CancellationToken ct)
    {
        if (await FindAuthorizedScopeAsync(request.CropSeasonId, ct) is null)
        {
            return Result.Failure<PaginatedList<PhiEvidenceItemDto>>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        return Result.Success(await queries.GetPageAsync(request.CropSeasonId, request.PageNumber, request.PageSize, ct));
    }

    private Task<PhiEvidenceScope?> FindAuthorizedScopeAsync(Guid cropSeasonId, CancellationToken ct)
    {
        if (currentUser.IsInRole(Roles.CooperativeRepresentative))
        {
            return queries.FindScopeAsync(cropSeasonId, ownerId: null, ct);
        }

        return currentUser.IsInRole(Roles.OrchardOwner)
            ? queries.FindScopeAsync(cropSeasonId, currentUser.Id, ct)
            : Task.FromResult<PhiEvidenceScope?>(null);
    }
}
