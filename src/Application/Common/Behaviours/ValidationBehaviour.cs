using FluentValidation;
using FluentValidation.Results;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class ValidationBehaviour<TRequest, TResponse>(
    IEnumerable<IValidator<TRequest>> validators,
    IResultFailureFactory<TResponse> failureFactory)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ValidationContext<TRequest>? context = null;
        List<ValidationFailure>? failures = null;
        var hasPaginatedValidator = false;

        foreach (var validator in validators)
        {
            context ??= new ValidationContext<TRequest>(request);

            if (validator is IPaginatedRequestValidator)
            {
                hasPaginatedValidator = true;
            }

            var result = await validator.ValidateAsync(context, cancellationToken);
            if (result.Errors is { Count: > 0 })
            {
                failures ??= [];
                failures.AddRange(result.Errors.Where(f => f is not null));
            }
        }

        if (!hasPaginatedValidator)
        {
            var fallbackResult = request switch
            {
                IPaginatedQuery paginated => await DefaultPaginatedQueryValidator.Instance.ValidateAsync(paginated, cancellationToken),
                IWindowedPaginatedQuery windowed => await DefaultWindowedPaginatedQueryValidator.Instance.ValidateAsync(windowed, cancellationToken),
                IWorkerPortalPaginatedQuery workerPortal => await DefaultWorkerPortalPaginatedQueryValidator.Instance.ValidateAsync(workerPortal, cancellationToken),
                _ => null
            };

            if (fallbackResult is { Errors.Count: > 0 })
            {
                failures ??= [];
                failures.AddRange(fallbackResult.Errors.Where(f => f is not null));
            }
        }

        if (failures is not { Count: > 0 })
        {
            return await next();
        }

        var validationErrors = failures
            .Select(f => new ValidationErrorItem(
                PropertyPathNormalizer.Normalize(f.PropertyName),
                !string.IsNullOrWhiteSpace(f.ErrorCode) && ValidationCodeRegex.ThreeSegments().IsMatch(f.ErrorCode)
                    ? f.ErrorCode
                    : ValidationErrorCodes.UnknownRule,
                f.ErrorMessage))
            .ToList();

        var validationError = ValidationError.FromItems(validationErrors);

        return failureFactory.Create(validationError);
    }
}
