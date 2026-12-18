using FluentValidation;
using HQSCare.Application.Common.Messaging;

using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Common.Validation;

internal interface IPaginatedRequestValidator;

public abstract class PaginatedQueryValidator<TQuery> : AbstractValidator<TQuery>, IPaginatedRequestValidator
    where TQuery : IPaginatedQuery
{
    protected PaginatedQueryValidator(int maxPageSize = PaginationValidationExtensions.DefaultMaxPageSize)
    {
        this.ApplyPaginationRules(maxPageSize);
    }
}

public abstract class WindowedPaginatedQueryValidator<TQuery> : AbstractValidator<TQuery>, IPaginatedRequestValidator
    where TQuery : IWindowedPaginatedQuery
{
    protected WindowedPaginatedQueryValidator(
        string pageNumberOutOfRangeCode = WorkerPortalValidationCodes.PageNumberOutOfRange,
        string pageSizeOutOfRangeCode = WorkerPortalValidationCodes.PageSizeOutOfRange,
        string pageWindowExceededCode = WorkerPortalValidationCodes.PageWindowExceeded,
        int maxPageSize = PaginationValidationExtensions.DefaultMaxPageSize,
        long maxOffsetWindow = PaginationValidationExtensions.WorkerPortalMaxOffsetWindow)
    {
        this.ApplyWindowedPaginationRules(
            pageNumberOutOfRangeCode,
            pageSizeOutOfRangeCode,
            pageWindowExceededCode,
            maxPageSize,
            maxOffsetWindow);
    }
}

public abstract class WorkerPortalPaginatedQueryValidator<TQuery> : AbstractValidator<TQuery>, IPaginatedRequestValidator
    where TQuery : IWorkerPortalPaginatedQuery
{
    protected WorkerPortalPaginatedQueryValidator(int maxPageSize = PaginationValidationExtensions.DefaultMaxPageSize)
    {
        this.ApplyWorkerPortalLongPaginationRules(maxPageSize);
    }
}

internal sealed class DefaultPaginatedQueryValidator : AbstractValidator<IPaginatedQuery>
{
    public static readonly DefaultPaginatedQueryValidator Instance = new();

    public DefaultPaginatedQueryValidator()
    {
        this.ApplyPaginationRules();
    }
}

internal sealed class DefaultWindowedPaginatedQueryValidator : AbstractValidator<IWindowedPaginatedQuery>
{
    public static readonly DefaultWindowedPaginatedQueryValidator Instance = new();

    public DefaultWindowedPaginatedQueryValidator()
    {
        this.ApplyWindowedPaginationRules();
    }
}

internal sealed class DefaultWorkerPortalPaginatedQueryValidator : AbstractValidator<IWorkerPortalPaginatedQuery>
{
    public static readonly DefaultWorkerPortalPaginatedQueryValidator Instance = new();

    public DefaultWorkerPortalPaginatedQueryValidator()
    {
        this.ApplyWorkerPortalLongPaginationRules();
    }
}
