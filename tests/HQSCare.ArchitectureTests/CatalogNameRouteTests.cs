using System.Reflection;
using HQSCare.Api.Controllers;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class CatalogNameRouteTests
{
    [TestCase(typeof(FruitTypesController), "fruit-types")]
    [TestCase(typeof(VarietiesController), "varieties")]
    public void CatalogNameRoutes_RequireTheApprovedRoles(Type controller, string segment)
    {
        var create = controller.GetMethod("CreateByNameAsync")!;
        var lookup = controller.GetMethod("GetNameOptionsAsync")!;
        var catalogRoles = controller.GetCustomAttribute<AuthorizeAttribute>()?.Roles?.Split(',');
        string[] expectedCatalogRoles = [Roles.CooperativeRepresentative, Roles.OrchardOwner];

        Assert.Multiple(() =>
        {
            Assert.That(catalogRoles, Is.EquivalentTo(expectedCatalogRoles));
            Assert.That(create.GetCustomAttribute<HttpPostAttribute>()?.Template, Is.EqualTo($"~/api/{segment}/by-name"));
            Assert.That(create.GetCustomAttribute<AuthorizeAttribute>()?.Roles, Is.EqualTo(Roles.CooperativeRepresentative));
            Assert.That(create.GetCustomAttribute<AllowAnonymousAttribute>(), Is.Null);
            Assert.That(lookup.GetCustomAttribute<HttpGetAttribute>()?.Template, Is.EqualTo($"~/api/{segment}/name-options"));
            Assert.That(lookup.GetCustomAttribute<AuthorizeAttribute>(), Is.Null);
            Assert.That(lookup.GetCustomAttribute<AllowAnonymousAttribute>(), Is.Null);
        });
    }
}
