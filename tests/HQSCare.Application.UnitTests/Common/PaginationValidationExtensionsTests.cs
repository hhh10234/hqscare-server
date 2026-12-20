using FluentValidation.TestHelper;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public sealed class PaginationValidationExtensionsTests
{
    private sealed record SamplePagedQuery(int PageNumber, int PageSize) : IPaginatedQuery;

    private sealed class SamplePagedQueryValidator(int maxPageSize = PaginationValidationExtensions.DefaultMaxPageSize)
        : PaginatedQueryValidator<SamplePagedQuery>(maxPageSize);

    private sealed record SampleWindowedQuery(int PageNumber, int PageSize) : IWindowedPaginatedQuery;

    private sealed class SampleWindowedQueryValidator : WindowedPaginatedQueryValidator<SampleWindowedQuery>
    {
    }

    private sealed record SampleLongPagedQuery(long PageNumber, int PageSize) : IWorkerPortalPaginatedQuery;

    private sealed class SampleLongPagedQueryValidator : WorkerPortalPaginatedQueryValidator<SampleLongPagedQuery>
    {
    }

    [Test]
    public void ApplyPaginationRules_ValidAndInvalidBounds_EnforcesRangeAndIntOffsetOverflow()
    {
        var validator = new SamplePagedQueryValidator();

        var validBoundary = validator.TestValidate(new SamplePagedQuery(21_474_837, 100));
        var overflow = validator.TestValidate(new SamplePagedQuery(21_474_838, 100));
        var pageZero = validator.TestValidate(new SamplePagedQuery(0, 20));
        var sizeZero = validator.TestValidate(new SamplePagedQuery(1, 0));
        var sizeTooLarge = validator.TestValidate(new SamplePagedQuery(1, 101));

        Assert.Multiple(() =>
        {
            validBoundary.ShouldNotHaveAnyValidationErrors();

            overflow.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithErrorMessage("Page number is too large for the specified page size.");

            pageZero.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
                .WithErrorMessage("Page number must be at least 1.");

            sizeZero.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
                .WithErrorMessage("Page size must be between 1 and 100.");

            sizeTooLarge.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
                .WithErrorMessage("Page size must be between 1 and 100.");
        });
    }

    [Test]
    public void ApplyWindowedPaginationRules_EnforcesMaxOffsetWindowCeiling()
    {
        var validator = new SampleWindowedQueryValidator();

        var validBoundary = validator.TestValidate(new SampleWindowedQuery(501, 20));
        var exceeded = validator.TestValidate(new SampleWindowedQuery(501, 21));
        var pageZeroWithBadSize = validator.TestValidate(new SampleWindowedQuery(0, 0));

        Assert.Multiple(() =>
        {
            validBoundary.ShouldNotHaveAnyValidationErrors();

            exceeded.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageWindowExceeded);

            pageZeroWithBadSize.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);

            Assert.That(
                pageZeroWithBadSize.Errors
                    .Where(e => e.PropertyName == nameof(SampleWindowedQuery.PageNumber))
                    .Select(e => e.ErrorCode),
                Is.EqualTo(new[] { WorkerPortalValidationCodes.PageNumberOutOfRange }));
        });
    }

    [Test]
    public void ApplyWorkerPortalLongPaginationRules_EnforcesMaxSafeJsonInteger()
    {
        var validator = new SampleLongPagedQueryValidator();

        var maxValid = validator.TestValidate(new SampleLongPagedQuery(WorkerPortalPaginatedList<object>.MaxSafeJsonInteger, 100));
        var aboveSafe = validator.TestValidate(new SampleLongPagedQuery(WorkerPortalPaginatedList<object>.MaxSafeJsonInteger + 1, 20));
        var zeroPage = validator.TestValidate(new SampleLongPagedQuery(0, 20));
        var oversized = validator.TestValidate(new SampleLongPagedQuery(1, 101));

        Assert.Multiple(() =>
        {
            maxValid.ShouldNotHaveAnyValidationErrors();

            aboveSafe.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);

            zeroPage.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(WorkerPortalValidationCodes.PageNumberOutOfRange);

            oversized.ShouldHaveValidationErrorFor(x => x.PageSize)
                .WithErrorCode(WorkerPortalValidationCodes.PageSizeOutOfRange);
        });
    }
}
