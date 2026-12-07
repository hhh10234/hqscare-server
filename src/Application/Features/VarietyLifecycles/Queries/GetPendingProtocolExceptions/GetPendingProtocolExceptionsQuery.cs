using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetPendingProtocolExceptions;

public sealed record GetPendingProtocolExceptionsQuery(
    CarePlanAdjustmentApprovalStatus? ApprovalStatus = null,
    Guid? VarietyId = null,
    Guid? MemberOrchardId = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<ProtocolExceptionItemDto>>>;

public sealed class GetPendingProtocolExceptionsQueryValidator : AbstractValidator<GetPendingProtocolExceptionsQuery>
{
    public GetPendingProtocolExceptionsQueryValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}

internal sealed class GetPendingProtocolExceptionsQueryHandler(IVarietyLifecycleQueries queries)
    : IRequestHandler<GetPendingProtocolExceptionsQuery, Result<PaginatedList<ProtocolExceptionItemDto>>>
{
    public async Task<Result<PaginatedList<ProtocolExceptionItemDto>>> Handle(
        GetPendingProtocolExceptionsQuery request,
        CancellationToken cancellationToken)
    {
        var result = await queries.GetProtocolExceptionsPagedAsync(
            request.ApprovalStatus,
            request.VarietyId,
            request.MemberOrchardId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
