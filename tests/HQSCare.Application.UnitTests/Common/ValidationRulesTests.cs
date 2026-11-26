using System.Reflection;
using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Validators;
using HQSCare.Application.Common.Messaging;
using MediatR;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ValidationRulesTests
{
    private static readonly Regex _threeSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Assembly _applicationAssembly = typeof(AssemblyMarker).Assembly;

    public sealed record MissingRuleCommandFixture(string RequiredField, string? OptionalField) : ICommand;

    public sealed class MissingRuleCommandValidatorFixture : AbstractValidator<MissingRuleCommandFixture>
    {
        public MissingRuleCommandValidatorFixture()
        {
            RuleFor(x => x.RequiredField)
                .MaximumLength(50)
                .WithErrorCode("Fixture.Field.TooLong")
                .WithMessage("Field is too long.");
        }
    }

    public sealed record ValidRuleCommandFixture(string RequiredField) : ICommand;

    public sealed class ValidRuleCommandValidatorFixture : AbstractValidator<ValidRuleCommandFixture>
    {
        public ValidRuleCommandValidatorFixture()
        {
            RuleFor(x => x.RequiredField)
                .NotEmpty()
                .WithErrorCode("Fixture.Field.Required")
                .WithMessage("Field is required.");
        }
    }

    public sealed record NoValidatorCommandFixture(string RequiredField) : ICommand;

    private static IValidator CreateValidator(Type type)
    {
        var constructor = type.GetConstructor(Type.EmptyTypes) ?? type.GetConstructor([typeof(TimeProvider)])
            ?? throw new InvalidOperationException($"Validator {type.Name} requires an explicit test dependency registration.");
        var parameters = constructor.GetParameters();
        if (parameters.Length == 0)
        {
            return (IValidator)constructor.Invoke(null);
        }
        if (parameters.Length == 1 && parameters[0].ParameterType == typeof(TimeProvider))
        {
            return (IValidator)constructor.Invoke([TimeProvider.System]);
        }
        throw new InvalidOperationException($"Validator {type.Name} requires an explicit test dependency registration.");
    }

    public static List<string> ScanViolations(IEnumerable<Type> requestTypes, IEnumerable<Type> validatorTypes)
    {
        var nullabilityContext = new NullabilityInfoContext();
        var violations = new List<string>();
        var validatorTypeList = validatorTypes.ToList();

        foreach (var requestType in requestTypes)
        {
            var nonNullableRefProps = requestType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => !p.PropertyType.IsValueType)
                .Where(p =>
                {
                    var nullability = nullabilityContext.Create(p);
                    return nullability.WriteState == NullabilityState.NotNull ||
                           (nullability.WriteState == NullabilityState.Unknown && nullability.ReadState == NullabilityState.NotNull);
                })
                .ToList();

            if (nonNullableRefProps.Count == 0)
            {
                continue;
            }

            var validatorType = validatorTypeList.FirstOrDefault(v =>
                typeof(IValidator<>).MakeGenericType(requestType).IsAssignableFrom(v));

            if (validatorType is null)
            {
                foreach (var prop in nonNullableRefProps)
                {
                    violations.Add($"{requestType.Name} has non-nullable reference property {prop.Name} but no validator is registered.");
                }
                continue;
            }

            var validator = CreateValidator(validatorType);
            var descriptor = validator.CreateDescriptor();

            foreach (var prop in nonNullableRefProps)
            {
                var rulesForProp = descriptor.Rules.Where(r => r.PropertyName == prop.Name);
                var hasRequiredRule = rulesForProp.Any(r =>
                    r.Components.Any(c => c.Validator is INotEmptyValidator or INotNullValidator));

                if (!hasRequiredRule)
                {
                    violations.Add($"{requestType.Name}.{prop.Name} is a non-nullable reference type but has no NotEmpty or NotNull rule in {validatorType.Name}.");
                }
            }
        }

        return violations;
    }

    [Test]
    public void All_Validators_Rules_Should_Have_Three_Segment_ErrorCode()
    {
        var validatorTypes = _applicationAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IValidator).IsAssignableFrom(t))
            .ToList();

        Assert.That(validatorTypes, Has.Count.GreaterThanOrEqualTo(10),
            "Should discover at least 10 validators in Application assembly.");

        var violations = new List<string>();

        foreach (var validatorType in validatorTypes)
        {
            var validator = CreateValidator(validatorType);
            var descriptor = validator.CreateDescriptor();

            foreach (var rule in descriptor.Rules)
            {
                foreach (var component in rule.Components)
                {
                    var errorCode = component.ErrorCode;

                    if (string.IsNullOrWhiteSpace(errorCode) || !_threeSegmentRegex.IsMatch(errorCode))
                    {
                        violations.Add(
                            $"{validatorType.Name}.{rule.PropertyName} -> Validator: {component.Validator.GetType().Name}, ErrorCode: '{errorCode ?? "<null>"}'");
                    }
                }
            }
        }

        Assert.That(violations, Is.Empty,
            $"The following validator rules do not have a valid 3-segment ErrorCode ({{Aggregate}}.{{Field}}.{{Rule}}):\n{string.Join("\n", violations)}");
    }

    [Test]
    public void NonNullableReferenceProperties_WhenRuleMissingInFixture_ReportsViolation()
    {
        var violations = ScanViolations(
            [typeof(MissingRuleCommandFixture)],
            [typeof(MissingRuleCommandValidatorFixture)]);

        Assert.Multiple(() =>
        {
            Assert.That(violations, Has.Count.EqualTo(1));
            Assert.That(violations[0], Does.Contain("MissingRuleCommandFixture.RequiredField"));
        });
    }

    [Test]
    public void NonNullableReferenceProperties_WhenCommandHasNoValidator_ReportsMissingValidator()
    {
        var violations = ScanViolations(
            [typeof(NoValidatorCommandFixture)],
            []);

        Assert.Multiple(() =>
        {
            Assert.That(violations, Has.Count.EqualTo(1));
            Assert.That(violations[0], Does.Contain("NoValidatorCommandFixture"));
        });
    }

    [Test]
    public void NonNullableReferenceProperties_WhenRulePresentInFixture_HasNoViolations()
    {
        var violations = ScanViolations(
            [typeof(ValidRuleCommandFixture)],
            [typeof(ValidRuleCommandValidatorFixture)]);

        Assert.That(violations, Is.Empty);
    }

    [Test]
    public void All_Application_Commands_And_Queries_NonNullableReferenceProperties_Must_Have_NotEmpty_Or_NotNull_Rule()
    {
        var requestTypes = _applicationAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

        var validatorTypes = _applicationAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IValidator).IsAssignableFrom(t))
            .ToList();

        var violations = ScanViolations(requestTypes, validatorTypes);

        Assert.That(violations, Is.Empty,
            $"The following Command/Query non-nullable reference properties do not have a NotEmpty or NotNull rule:\n{string.Join("\n", violations)}");
    }
}
