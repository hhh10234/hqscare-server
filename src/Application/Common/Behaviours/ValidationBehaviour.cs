using FluentValidation;
using FluentValidation.Results;
using HQSCare.Application.Common.Interfaces;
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
        if (!validators.Any())
        {
            return await next();
        }

        var context = new ValidationContext<TRequest>(request);

        var failures = new List<ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            if (result.Errors is { Count: > 0 })
            {
                failures.AddRange(result.Errors.Where(f => f is not null));
            }
        }

        if (failures.Count == 0)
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

