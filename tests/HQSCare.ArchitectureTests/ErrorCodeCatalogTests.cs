using System.Reflection;
using System.Text.RegularExpressions;
using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class ErrorCodeCatalogTests
{
    private static readonly Regex _twoSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Regex _threeSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Assembly _domainAssembly = typeof(HQSCare.Domain.AssemblyMarker).Assembly;
    private static readonly Assembly _applicationAssembly = typeof(HQSCare.Application.AssemblyMarker).Assembly;
    private static readonly Assembly _apiAssembly = typeof(HQSCare.Api.AssemblyMarker).Assembly;

    [Test]
    public void Domain_Errors_Classes_Should_Only_Contain_Two_Segment_Codes()
    {
        var domainErrors = GetDomainErrorsCodes();

        Assert.That(domainErrors, Is.Not.Empty, "Should discover error codes in Domain catalog.");

        foreach (var (source, code) in domainErrors)
        {
            Assert.That(_twoSegmentRegex.IsMatch(code), Is.True,
                $"Error code '{code}' from '{source}' must match 2-segment format {{Aggregate}}.{{RuleName}}");
        }
    }

    [Test]
    public void ErrorCodes_Classes_Should_Only_Contain_Two_Segment_Codes()
    {
        var errorCodes = GetErrorCodesConstants();

        Assert.That(errorCodes, Is.Not.Empty, "Should discover error codes in *ErrorCodes classes.");

        foreach (var (source, code) in errorCodes)
        {
            Assert.That(_twoSegmentRegex.IsMatch(code), Is.True,
                $"Error code '{code}' from '{source}' must match 2-segment format {{Aggregate}}.{{RuleName}}");
        }
    }

    [Test]
    public void ValidationCodes_Classes_Should_Only_Contain_Three_Segment_Codes()
    {
        var validationCodes = GetValidationCodesConstants();

        Assert.That(validationCodes, Is.Not.Empty, "Should discover validation codes in *ValidationCodes classes.");

        foreach (var (source, code) in validationCodes)
        {
            Assert.That(_threeSegmentRegex.IsMatch(code), Is.True,
                $"Validation code '{code}' from '{source}' must match 3-segment format {{Aggregate}}.{{Field}}.{{Rule}}");
        }
    }

    [Test]
    public void All_Error_And_Validation_Codes_Across_All_Assemblies_Should_Be_Unique()
    {
        var domainCodes = GetDomainErrorsCodes().Select(x => (x.Code, x.Source)).ToList();
        var errorCodes = GetErrorCodesConstants().Select(x => (x.Code, x.Source)).ToList();
        var validationCodes = GetValidationCodesConstants().Select(x => (x.Code, x.Source)).ToList();

        var all = domainCodes.Concat(errorCodes).Concat(validationCodes).ToList();

        var duplicates = all
            .GroupBy(x => x.Code)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} declared in: {string.Join(", ", g.Select(x => x.Source))}")
            .ToList();

        Assert.That(duplicates, Is.Empty,
            $"Duplicate error codes found across assemblies:\n{string.Join("\n", duplicates)}");
    }

    private static List<(string Source, string Code)> GetDomainErrorsCodes()
    {
        var result = new List<(string Source, string Code)>();

        var errorCatalogTypes = _domainAssembly.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("Errors", StringComparison.Ordinal));

        foreach (var type in errorCatalogTypes)
        {
            // Fields
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(Error));

            foreach (var field in fields)
            {
                if (field.GetValue(null) is Error error && error != Error.None)
                {
                    result.Add(($"{type.Name}.{field.Name}", error.Code));
                }
            }

            // Properties
            var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(p => p.PropertyType == typeof(Error));

            foreach (var prop in properties)
            {
                if (prop.GetValue(null) is Error error && error != Error.None)
                {
                    result.Add(($"{type.Name}.{prop.Name}", error.Code));
                }
            }

            // Methods returning Error (e.g. NotFound(Guid id))
            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.ReturnType == typeof(Error) && !m.IsSpecialName);

            foreach (var method in methods)
            {
                var parameters = method.GetParameters();
                var dummyArgs = parameters.Select(p => p.ParameterType switch
                {
                    { } t when t == typeof(Guid) => (object)Guid.NewGuid(),
                    { } t when t == typeof(string) => "sample",
                    { } t when t == typeof(int) => 1,
                    _ => null!
                }).ToArray();

                if (method.Invoke(null, dummyArgs) is Error error && error != Error.None)
                {
                    result.Add(($"{type.Name}.{method.Name}(...)", error.Code));
                }
            }
        }

        return result;
    }

    private static List<(string Source, string Code)> GetErrorCodesConstants()
    {
        var result = new List<(string Source, string Code)>();
        var assemblies = new[] { _applicationAssembly, _apiAssembly };

        foreach (var assembly in assemblies)
        {
            var types = assembly.GetTypes()
                .Where(t => t.IsClass && t.Name.EndsWith("ErrorCodes", StringComparison.Ordinal));

            foreach (var type in types)
            {
                var fields = type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                    .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string));

                foreach (var field in fields)
                {
                    var value = (string)field.GetRawConstantValue()!;
                    result.Add(($"{type.Name}.{field.Name}", value));
                }
            }
        }

        return result;
    }

    private static List<(string Source, string Code)> GetValidationCodesConstants()
    {
        var result = new List<(string Source, string Code)>();

        var types = _applicationAssembly.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("ValidationCodes", StringComparison.Ordinal));

        foreach (var type in types)
        {
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string));

            foreach (var field in fields)
            {
                var value = (string)field.GetRawConstantValue()!;
                result.Add(($"{type.Name}.{field.Name}", value));
            }
        }

        return result;
    }
}
