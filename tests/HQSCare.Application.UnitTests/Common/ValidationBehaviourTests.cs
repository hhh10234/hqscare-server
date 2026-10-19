using FluentValidation;
using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using MediatR;
using NUnit.Framework;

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
}
