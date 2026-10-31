using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class ArchitectureTests
{
    private static readonly Assembly _domainAssembly = typeof(HQSCare.Domain.AssemblyMarker).Assembly;
    private static readonly Assembly _applicationAssembly = typeof(HQSCare.Application.AssemblyMarker).Assembly;
    private static readonly Assembly _infrastructureAssembly = typeof(HQSCare.Infrastructure.AssemblyMarker).Assembly;
    private static readonly Assembly _apiAssembly = typeof(HQSCare.Api.AssemblyMarker).Assembly;

    private const string _applicationNamespace = "HQSCare.Application";
    private const string _infrastructureNamespace = "HQSCare.Infrastructure";
    private const string _apiNamespace = "HQSCare.Api";
    private const string _entityFrameworkCoreNamespace = "Microsoft.EntityFrameworkCore";

    [Test]
    public void Domain_Should_Not_HaveDependencyOn_OtherProjects()
    {
        var result = Types.InAssembly(_domainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_applicationNamespace, _infrastructureNamespace, _apiNamespace)
            .GetResult();

        Assert.That(result.IsSuccessful, Is.True,
            () => $"Domain must not depend on Application, Infrastructure, or Api. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Test]
    public void Application_Should_Not_HaveDependencyOn_InfrastructureOrApi()
    {
        var result = Types.InAssembly(_applicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(_infrastructureNamespace, _apiNamespace)
            .GetResult();

        Assert.That(result.IsSuccessful, Is.True,
            () => $"Application must not depend on Infrastructure or Api. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Test]
    public void Infrastructure_Should_Not_HaveDependencyOn_Api()
    {
        var result = Types.InAssembly(_infrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOn(_apiNamespace)
            .GetResult();

        Assert.That(result.IsSuccessful, Is.True,
            () => $"Infrastructure must not depend on Api. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Test]
    public void Domain_And_Application_Should_Not_Reference_EntityFrameworkCore()
    {
        var domainResult = Types.InAssembly(_domainAssembly)
            .ShouldNot()
            .HaveDependencyOn(_entityFrameworkCoreNamespace)
            .GetResult();

        var applicationResult = Types.InAssembly(_applicationAssembly)
            .ShouldNot()
            .HaveDependencyOn(_entityFrameworkCoreNamespace)
            .GetResult();

        Assert.Multiple(() =>
        {
            Assert.That(domainResult.IsSuccessful, Is.True,
                () => $"Domain must not reference EF Core. Violations: {string.Join(", ", domainResult.FailingTypeNames ?? [])}");
            Assert.That(applicationResult.IsSuccessful, Is.True,
                () => $"Application must not reference EF Core. Violations: {string.Join(", ", applicationResult.FailingTypeNames ?? [])}");
        });
    }

    [Test]
    public void Controllers_Should_Inherit_From_ControllerBase()
    {
        var result = Types.InAssembly(_apiAssembly)
            .That()
            .HaveNameEndingWith("Controller")
            .And()
            .AreClasses()
            .And()
            .AreNotAbstract()
            .Should()
            .Inherit(typeof(ControllerBase))
            .GetResult();

        Assert.That(result.IsSuccessful, Is.True,
            () => $"Controllers must inherit from ControllerBase or ApiControllerBase. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Test]
    public void Domain_Repositories_Should_Be_Interfaces()
    {
        var result = Types.InAssembly(_domainAssembly)
            .That()
            .HaveNameEndingWith("Repository")
            .Should()
            .BeInterfaces()
            .GetResult();

        Assert.That(result.IsSuccessful, Is.True,
            () => $"Domain repositories must be interfaces. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Test]
    public void ValidationCodes_Should_Only_Reside_In_Application()
    {
        var nonApplicationAssemblies = new[] { _domainAssembly, _infrastructureAssembly, _apiAssembly };
        var violations = nonApplicationAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Name.EndsWith("ValidationCodes", StringComparison.Ordinal))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.That(violations, Is.Empty,
            $"ValidationCodes classes must only reside in Application. Violations: {string.Join(", ", violations)}");
    }

    [Test]
    public void Errors_Classes_Should_Only_Reside_In_Domain()
    {
        var nonDomainAssemblies = new[] { _applicationAssembly, _infrastructureAssembly, _apiAssembly };
        var violations = nonDomainAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && t.Name.EndsWith("Errors", StringComparison.Ordinal))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.That(violations, Is.Empty,
            $"Classes ending with 'Errors' must only reside in Domain. Violations: {string.Join(", ", violations)}");
    }

    [Test]
    public void ErrorCodes_Should_Not_Reside_In_Domain()
    {
        var violations = _domainAssembly.GetTypes()
            .Where(t => t.Name.EndsWith("ErrorCodes", StringComparison.Ordinal))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.That(violations, Is.Empty,
            $"ErrorCodes classes must not reside in Domain. Violations: {string.Join(", ", violations)}");
    }

    [Test]
    public void Domain_Should_Not_Contain_ValidationError()
    {
        var violations = _domainAssembly.GetTypes()
            .Where(t => t.Name == "ValidationError" || t.Name == "ValidationErrorItem")
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        Assert.That(violations, Is.Empty,
            $"ValidationError and ValidationErrorItem must not reside in Domain. Violations: {string.Join(", ", violations)}");
    }

    private static void AssertPasses(TestResult result, string reason)
    {
        var offenders = result.FailingTypeNames is { Count: > 0 }
            ? string.Join(Environment.NewLine + "  - ", result.FailingTypeNames)
            : "(none)";

        Assert.That(result.IsSuccessful, Is.True,
            $"{reason}{Environment.NewLine}Offending types:{Environment.NewLine}  - {offenders}");
    }

    [Test]
    public void Controllers_ShouldNotDependOn_DbContext()
    {
        var controllerTypes = Types.InAssembly(_apiAssembly)
            .That().HaveNameEndingWith("Controller");

        Assert.That(controllerTypes.GetTypes().Count(), Is.GreaterThanOrEqualTo(3),
            "Filter should match at least 3 controllers in Api assembly.");

        var result = controllerTypes
            .ShouldNot()
            .HaveDependencyOn(_entityFrameworkCoreNamespace)
            .GetResult();

        AssertPasses(result, "Controllers must not access DbContext directly.");
    }

    [Test]
    public void Handlers_ShouldBe_InternalAndSealed()
    {
        var handlerTypes = Types.InAssembly(_applicationAssembly)
            .That().ImplementInterface(typeof(MediatR.IRequestHandler<,>));

        Assert.That(handlerTypes.GetTypes().Count(), Is.GreaterThanOrEqualTo(11),
            "Filter should match at least 11 handlers in Application assembly.");

        var result = handlerTypes
            .Should().NotBePublic()
            .And().BeSealed()
            .GetResult();

        AssertPasses(result, "Handlers must be internal sealed.");
    }

    [Test]
    public void Handlers_ShouldHaveName_EndingWithHandler()
    {
        var handlerTypes = Types.InAssembly(_applicationAssembly)
            .That().ImplementInterface(typeof(MediatR.IRequestHandler<,>));

        Assert.That(handlerTypes.GetTypes().Count(), Is.GreaterThanOrEqualTo(11),
            "Filter should match at least 11 handlers in Application assembly.");

        var result = handlerTypes
            .Should().HaveNameEndingWith("Handler")
            .GetResult();

        AssertPasses(result, "Handler type names must end with 'Handler'.");
    }

    [Test]
    public void Handlers_ShouldNotDependOn_IMediator()
    {
        var handlerTypes = Types.InAssembly(_applicationAssembly)
            .That().HaveNameEndingWith("Handler");

        Assert.That(handlerTypes.GetTypes().Count(), Is.GreaterThanOrEqualTo(11),
            "Filter should match at least 11 handler types in Application assembly.");

        var result = handlerTypes
            .ShouldNot()
            .HaveDependencyOnAny("MediatR.IMediator", "MediatR.ISender")
            .GetResult();

        AssertPasses(result, "A handler must not call another handler through IMediator or ISender.");
    }

    [Test]
    public void DataAccessClasses_ShouldBe_InternalAndSealed()
    {
        var dataAccessTypes = Types.InAssembly(_infrastructureAssembly)
            .That().HaveNameEndingWith("Repository").Or().HaveNameEndingWith("Queries")
            .And().AreClasses();

        Assert.That(dataAccessTypes.GetTypes().Count(), Is.GreaterThanOrEqualTo(1),
            "Filter should match at least 1 repository or queries class in Infrastructure assembly.");

        var result = dataAccessTypes
            .Should().NotBePublic()
            .And().BeSealed()
            .GetResult();

        AssertPasses(result, "Repository and Queries implementations must be internal sealed.");
    }

    private static readonly string[] _forbiddenIdentityProperties =
    [
        "UserId", "CurrentUserId", "CustomerId", "OwnerId",
        "CreatedBy", "CreatedById", "ModifiedBy", "TenantId", "AccountId",
    ];

    [Test]
    public void CommandsAndQueries_ShouldNotAccept_UserIdentityFromRequest()
    {
        var commandAndQueryTypes = _applicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true } or { IsValueType: true, IsEnum: false })
            .Where(t => t.Name.EndsWith("Command", StringComparison.Ordinal)
                     || t.Name.EndsWith("Query", StringComparison.Ordinal))
            .ToList();

        Assert.That(commandAndQueryTypes.Count, Is.GreaterThanOrEqualTo(11),
            "Filter should match at least 11 command/query types in Application assembly.");

        var offenders = commandAndQueryTypes
            .SelectMany(t => t.GetProperties().Select(p => new { Type = t, Prop = p }))
            .Where(x => _forbiddenIdentityProperties.Contains(x.Prop.Name, StringComparer.Ordinal))
            .Select(x => $"{x.Type.Name}.{x.Prop.Name}")
            .OrderBy(x => x)
            .ToList();

        Assert.That(offenders, Is.Empty,
            "Commands and Queries must not accept user identity from the request — "
            + "resolve it from ICurrentUser (JWT). See .rules/auth.md (ADR-014)."
            + Environment.NewLine + "Offenders:" + Environment.NewLine + "  - "
            + string.Join(Environment.NewLine + "  - ", offenders));
    }
}
