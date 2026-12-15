using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;

using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Common.Validation;

public static class PaginationValidationExtensions
{
    public const int DefaultMinPageNumber = 1;
    public const int DefaultMaxPageSize = 100;
    public const long WorkerPortalMaxOffsetWindow = 10_000L;

    public static void ApplyPaginationRules<T>(
        this AbstractValidator<T> validator,
        int maxPageSize = DefaultMaxPageSize)
        where T : IPaginatedQuery
    {
        validator.RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(DefaultMinPageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage($"Page number must be at least {DefaultMinPageNumber}.");

        validator.RuleFor(x => x.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage($"Page size must be between 1 and {maxPageSize}.");

        validator.RuleFor(x => x.PageNumber)
            .Must((query, pageNumber) => ((long)pageNumber - 1L) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number is too large for the specified page size.")
            .When(x => x.PageNumber >= DefaultMinPageNumber && x.PageSize >= 1);
    }

    public static void ApplyWindowedPaginationRules<T>(
        this AbstractValidator<T> validator,
        string pageNumberOutOfRangeCode = WorkerPortalValidationCodes.PageNumberOutOfRange,
        string pageSizeOutOfRangeCode = WorkerPortalValidationCodes.PageSizeOutOfRange,
        string pageWindowExceededCode = WorkerPortalValidationCodes.PageWindowExceeded,
        int maxPageSize = DefaultMaxPageSize,
        long maxOffsetWindow = WorkerPortalMaxOffsetWindow)
        where T : IWindowedPaginatedQuery
    {
        validator.RuleFor(x => x.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithErrorCode(pageSizeOutOfRangeCode)
            .WithMessage($"Page size must be between 1 and {maxPageSize}.");

        validator.RuleFor(x => x.PageNumber)
            .Cascade(CascadeMode.Stop)
            .GreaterThanOrEqualTo(DefaultMinPageNumber)
            .WithErrorCode(pageNumberOutOfRangeCode)
            .WithMessage($"Page number must be at least {DefaultMinPageNumber}.")
            .Must((query, pageNumber) =>
                query.PageSize < 1
                || query.PageSize > maxPageSize
                || ((long)pageNumber - 1L) * query.PageSize <= maxOffsetWindow)
            .WithErrorCode(pageWindowExceededCode)
            .WithMessage($"Page offset must not exceed {maxOffsetWindow}.");
    }

    public static void ApplyWorkerPortalLongPaginationRules<T>(
        this AbstractValidator<T> validator,
        int maxPageSize = DefaultMaxPageSize)
        where T : IWorkerPortalPaginatedQuery
    {
        validator.RuleFor(x => x.PageNumber)
            .InclusiveBetween(1L, WorkerPortalPaginatedList<object>.MaxSafeJsonInteger)
            .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange)
            .WithMessage($"Page number must be between 1 and {WorkerPortalPaginatedList<object>.MaxSafeJsonInteger}.");

        validator.RuleFor(x => x.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange)
            .WithMessage($"Page size must be between 1 and {maxPageSize}.");
    }
}
