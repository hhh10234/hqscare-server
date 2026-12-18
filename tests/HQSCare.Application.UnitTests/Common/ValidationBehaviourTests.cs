using FluentValidation;
using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ValidationBehaviourTests
{
    public sealed record SampleCommand(string Value) : IRequest<Result>;

    private sealed class SampleCommandWithoutErrorCodeValidator : AbstractValidator<SampleCommand>
    {
        public SampleCommandWithoutErrorCodeValidator()
        {
            RuleFor(x => x.Value)
                .NotEmpty()
                .WithMessage("Value is required.");
        }
    }

    private sealed class SampleCommandWithValidErrorCodeValidator : AbstractValidator<SampleCommand>
    {
        public SampleCommandWithValidErrorCodeValidator()
        {
            RuleFor(x => x.Value)
                .NotEmpty()
                .WithErrorCode("Sample.Value.Required")
                .WithMessage("Value is required.");
        }
    }

    [Test]
    public async Task Handle_WhenValidatorHasNoErrorCode_ShouldFallbackToCommonValidation()
    {
        // Arrange
        var validators = new IValidator<SampleCommand>[]
        {
            new SampleCommandWithoutErrorCodeValidator()
        };
        var failureFactory = new ResultFailureFactory();
        var behaviour = new ValidationBehaviour<SampleCommand, Result>(validators, failureFactory);

        var request = new SampleCommand(string.Empty);
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.TypeOf<ValidationError>());

        var valError = (ValidationError)result.Error;
        Assert.That(valError.ValidationErrors, Has.Count.EqualTo(1));
        Assert.That(valError.ValidationErrors[0].Code, Is.EqualTo("Common.Validation"));
    }

    [Test]
    public async Task Handle_WhenValidatorHasThreeSegmentErrorCode_ShouldPreserveErrorCode()
    {
        // Arrange
        var validators = new IValidator<SampleCommand>[]
        {
            new SampleCommandWithValidErrorCodeValidator()
        };
        var failureFactory = new ResultFailureFactory();
        var behaviour = new ValidationBehaviour<SampleCommand, Result>(validators, failureFactory);

        var request = new SampleCommand(string.Empty);
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.TypeOf<ValidationError>());

        var valError = (ValidationError)result.Error;
        Assert.That(valError.ValidationErrors, Has.Count.EqualTo(1));
        Assert.That(valError.ValidationErrors[0].Code, Is.EqualTo("Sample.Value.Required"));
    }

    public sealed class ConcurrencyTrackingState
    {
        private int _currentRunning;
        private int _maxConcurrency;

        public int MaxConcurrency => _maxConcurrency;

        public async Task EnterAsync()
        {
            var running = Interlocked.Increment(ref _currentRunning);
            int currentMax;
            do
            {
                currentMax = _maxConcurrency;
                if (running <= currentMax)
                {
                    break;
                }
            } while (Interlocked.CompareExchange(ref _maxConcurrency, running, currentMax) != currentMax);

            await Task.Delay(50);

            Interlocked.Decrement(ref _currentRunning);
        }
    }

    private sealed class AsyncTrackingValidator1 : AbstractValidator<SampleCommand>
    {
        public AsyncTrackingValidator1(ConcurrencyTrackingState state)
        {
            RuleFor(x => x.Value)
                .MustAsync(async (_, _) =>
                {
                    await state.EnterAsync();
                    return true;
                });
        }
    }

    private sealed class AsyncTrackingValidator2 : AbstractValidator<SampleCommand>
    {
        public AsyncTrackingValidator2(ConcurrencyTrackingState state)
        {
            RuleFor(x => x.Value)
                .MustAsync(async (_, _) =>
                {
                    await state.EnterAsync();
                    return true;
                });
        }
    }

    [Test]
    public async Task Handle_WhenMultipleAsyncValidatorsRegistered_ShouldExecuteSequentially()
    {
        // Arrange
        var state = new ConcurrencyTrackingState();
        var validators = new IValidator<SampleCommand>[]
        {
            new AsyncTrackingValidator1(state),
            new AsyncTrackingValidator2(state)
        };
        var failureFactory = new ResultFailureFactory();
        var behaviour = new ValidationBehaviour<SampleCommand, Result>(validators, failureFactory);

        var request = new SampleCommand("ValidValue");
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(state.MaxConcurrency, Is.EqualTo(1), "Validators must run sequentially with maximum concurrency equal to 1.");
    }

    public sealed record ComplexSampleCommand(List<string> Items) : IRequest<Result>;

    private sealed class ComplexSampleCommandValidator : AbstractValidator<ComplexSampleCommand>
    {
        public ComplexSampleCommandValidator()
        {
            RuleFor(x => x.Items)
                .Custom((items, context) =>
                {
                    context.AddFailure("Items[0].Name", "Item name is required.");
                });
        }
    }

    [Test]
    public async Task Handle_WhenPropertyNameHasNestedSegmentsAndIndexer_ShouldNormalizePropertyPathInErrorsAndValidationErrors()
    {
        // Arrange
        var validators = new IValidator<ComplexSampleCommand>[]
        {
            new ComplexSampleCommandValidator()
        };
        var failureFactory = new ResultFailureFactory();
        var behaviour = new ValidationBehaviour<ComplexSampleCommand, Result>(validators, failureFactory);

        var request = new ComplexSampleCommand(["InvalidItem"]);
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.TypeOf<ValidationError>());

        var valError = (ValidationError)result.Error;

        // Key in Errors dictionary must be normalized
        Assert.That(valError.Errors.ContainsKey("items[0].name"), Is.True, "Errors dictionary must use normalized property path 'items[0].name'");
        Assert.That(valError.Errors.ContainsKey("Items[0].Name"), Is.False, "Errors dictionary must not retain unnormalized path 'Items[0].Name'");

        // Field in ValidationErrors must be normalized
        Assert.That(valError.ValidationErrors, Has.Count.EqualTo(1));
        Assert.That(valError.ValidationErrors[0].Field, Is.EqualTo("items[0].name"));
    }

    public sealed record AutoPaginatedQuery(string? SearchTerm, int PageNumber = 1, int PageSize = 20)
        : IRequest<Result>, IPaginatedQuery;

    private sealed class AutoPaginatedQueryFilterOnlyValidator : AbstractValidator<AutoPaginatedQuery>
    {
        public AutoPaginatedQueryFilterOnlyValidator()
        {
            RuleFor(x => x.SearchTerm)
                .MaximumLength(5)
                .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        }
    }

    private sealed class AutoPaginatedQueryFullValidator : PaginatedQueryValidator<AutoPaginatedQuery>
    {
        public AutoPaginatedQueryFullValidator()
        {
            RuleFor(x => x.SearchTerm)
                .MaximumLength(5)
                .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        }
    }

    public sealed record AutoWindowedQuery(int PageNumber = 1, int PageSize = 20)
        : IRequest<Result>, IWindowedPaginatedQuery;

    public sealed record AutoWorkerLongQuery(long PageNumber = 1, int PageSize = 20)
        : IRequest<Result>, IWorkerPortalPaginatedQuery;

    [Test]
    public async Task Handle_WhenPaginatedQueryHasNoRegisteredValidator_ShouldAutoValidatePagination()
    {
        var behaviour = new ValidationBehaviour<AutoPaginatedQuery, Result>([], new ResultFailureFactory());
        var called = false;
        RequestHandlerDelegate<Result> next = () =>
        {
            called = true;
            return Task.FromResult(Result.Success());
        };

        var invalid = await behaviour.Handle(new AutoPaginatedQuery(null, PageNumber: 0, PageSize: 101), next, CancellationToken.None);
        var valid = await behaviour.Handle(new AutoPaginatedQuery(null, PageNumber: 1, PageSize: 20), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(called, Is.True);
            Assert.That(valid.IsSuccess, Is.True);
            Assert.That(invalid.IsFailure, Is.True);

            var valError = (ValidationError)invalid.Error;
            Assert.That(valError.ValidationErrors, Has.Count.EqualTo(2));
            (string Field, string Code)[] expectedErrors =
            [
                ("pageNumber", CommonValidationCodes.PageNumberOutOfRange),
                ("pageSize", CommonValidationCodes.PageSizeOutOfRange)
            ];
            Assert.That(valError.ValidationErrors.Select(e => (e.Field, e.Code)), Is.EquivalentTo(expectedErrors));
        });
    }

    [Test]
    public async Task Handle_WhenPaginatedQueryUsesPaginatedQueryValidator_ShouldNotDuplicatePaginationErrors()
    {
        var validators = new IValidator<AutoPaginatedQuery>[] { new AutoPaginatedQueryFullValidator() };
        var behaviour = new ValidationBehaviour<AutoPaginatedQuery, Result>(validators, new ResultFailureFactory());
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        var result = await behaviour.Handle(new AutoPaginatedQuery("123456", PageNumber: 0, PageSize: 20), next, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        var valError = (ValidationError)result.Error;
        Assert.That(valError.ValidationErrors, Has.Count.EqualTo(2));
        string[] expectedCodes =
        [
            CommonValidationCodes.SearchTermTooLong,
            CommonValidationCodes.PageNumberOutOfRange
        ];
        Assert.That(valError.ValidationErrors.Select(e => e.Code), Is.EquivalentTo(expectedCodes));
    }

    [Test]
    public async Task Handle_WhenPaginatedQueryValidatorForgotBaseClass_ShouldApplyFallbackAlongsideCustomRules()
    {
        var validators = new IValidator<AutoPaginatedQuery>[] { new AutoPaginatedQueryFilterOnlyValidator() };
        var behaviour = new ValidationBehaviour<AutoPaginatedQuery, Result>(validators, new ResultFailureFactory());
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        var result = await behaviour.Handle(new AutoPaginatedQuery("123456", PageNumber: 0, PageSize: 20), next, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        var valError = (ValidationError)result.Error;
        string[] expectedCodes =
        [
            CommonValidationCodes.SearchTermTooLong,
            CommonValidationCodes.PageNumberOutOfRange
        ];
        Assert.That(valError.ValidationErrors.Select(e => e.Code), Is.EquivalentTo(expectedCodes));
    }

    [Test]
    public async Task Handle_WhenWindowedAndWorkerLongQueriesHaveNoValidator_ShouldAutoValidateBounds()
    {
        var windowedBehaviour = new ValidationBehaviour<AutoWindowedQuery, Result>([], new ResultFailureFactory());
        var workerLongBehaviour = new ValidationBehaviour<AutoWorkerLongQuery, Result>([], new ResultFailureFactory());
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        var windowedExceeded = await windowedBehaviour.Handle(new AutoWindowedQuery(PageNumber: 501, PageSize: 21), next, CancellationToken.None);
        var workerTooLarge = await workerLongBehaviour.Handle(new AutoWorkerLongQuery(PageNumber: 9_007_199_254_740_992L, PageSize: 20), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(windowedExceeded.IsFailure, Is.True);
            var wErr = (ValidationError)windowedExceeded.Error;
            Assert.That(wErr.ValidationErrors.Select(e => e.Code), Is.EqualTo(new[] { WorkerPortalValidationCodes.PageWindowExceeded }));

            Assert.That(workerTooLarge.IsFailure, Is.True);
            var lErr = (ValidationError)workerTooLarge.Error;
            Assert.That(lErr.ValidationErrors.Select(e => e.Code), Is.EqualTo(new[] { WorkerPortalValidationCodes.PageNumberOutOfRange }));
        });
    }
}
