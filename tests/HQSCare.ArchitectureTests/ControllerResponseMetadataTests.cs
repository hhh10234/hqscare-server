using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class ControllerResponseMetadataTests
{
    [Test]
    public void ApiActions_ShouldDeclare_RequiredErrorResponses()
    {
        var actions = GetApiActions();
        var authorizedCount = actions.Count(x => RequiresAuthorization(GetMetadata(x.Controller, x.Action)));

        Assert.Multiple(() =>
        {
            Assert.That(actions, Is.Not.Empty, "The scan must discover controller actions in the Api assembly.");
            Assert.That(authorizedCount, Is.GreaterThan(0), "The scan must include authorized actions.");
        });

        var violations = actions.SelectMany(x => GetMissingResponses(x.Controller, x.Action)).ToArray();
        Assert.That(violations, Is.Empty,
            "Actions must declare all metadata-derived error responses:" + Environment.NewLine
            + string.Join(Environment.NewLine, violations));
    }

    [Test]
    public void ApiErrorResponses_ShouldDeclare_ProblemDetails()
    {
        var actions = GetApiActions();
        Assert.That(actions, Is.Not.Empty, "The scan must discover controller actions in the Api assembly.");
        Assert.That(actions.SelectMany(x => GetErrorResponses(x.Controller, x.Action)), Is.Not.Empty,
            "The scan must include declared 4xx responses.");

        var violations = actions.SelectMany(x => GetBodyTypeViolations(x.Controller, x.Action)).ToArray();
        Assert.That(violations, Is.Empty,
            "All declared 4xx responses must use ProblemDetails:" + Environment.NewLine
            + string.Join(Environment.NewLine, violations));
    }

    [TestCase(typeof(RoleController), nameof(RoleController.Anonymous), new int[0])]
    [TestCase(typeof(RoleController), nameof(RoleController.Restricted), new[] { 401, 403 })]
    [TestCase(typeof(AnonymousController), nameof(AnonymousController.Authorized), new int[0])]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.Authenticated), new[] { 401 })]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.PolicyProtected), new[] { 401, 403 })]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.CustomPolicy), new[] { 401, 403 })]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.CustomRole), new[] { 401, 403 })]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.CustomAnonymous), new int[0])]
    [TestCase(typeof(BindingController), nameof(BindingController.QueryNumber), new int[0])]
    [TestCase(typeof(BindingController), nameof(BindingController.QueryGuid), new int[0])]
    [TestCase(typeof(BindingController), nameof(BindingController.QueryString), new int[0])]
    [TestCase(typeof(BindingController), nameof(BindingController.QueryModel), new[] { 400 })]
    [TestCase(typeof(BindingController), nameof(BindingController.ExplicitBody), new[] { 400 })]
    [TestCase(typeof(BindingController), nameof(BindingController.InferredBody), new[] { 400 })]
    [TestCase(typeof(BindingController), nameof(BindingController.CancellationOnly), new int[0])]
    [TestCase(typeof(BindingController), nameof(BindingController.ServiceModel), new int[0])]
    [TestCase(typeof(RateLimitedController), nameof(RateLimitedController.First), new[] { 429 })]
    [TestCase(typeof(RateLimitedController), nameof(RateLimitedController.Second), new[] { 429 })]
    [TestCase(typeof(AuthenticationController), nameof(AuthenticationController.RateLimited), new[] { 429 })]
    [TestCase(typeof(InheritedController), nameof(InheritedController.InheritedAction), new[] { 401, 403 })]
    [TestCase(typeof(InheritedController), nameof(InheritedController.OwnAction), new[] { 401, 403 })]
    public void RequiredStatusCodes_SampleAction_ShouldMatchExactSet(Type controller, string actionName, int[] expected)
    {
        var action = controller.GetMethod(actionName)!;
        Assert.That(GetRequiredStatusCodes(controller, action), Is.EquivalentTo(expected));
    }

    [Test]
    public void GenericProblemDetailsResponses_ShouldCountAs_DeclaredAndCorrectlyTyped()
    {
        var controller = typeof(ResponseController);
        var action = controller.GetMethod(nameof(ResponseController.GenericResponses))!;
        int[] expected = [400, 401];

        Assert.Multiple(() =>
        {
            Assert.That(GetRequiredStatusCodes(controller, action), Is.EquivalentTo(expected));
            Assert.That(GetErrorResponses(controller, action).Select(x => x.StatusCode), Is.EquivalentTo(expected));
            Assert.That(GetMissingResponses(controller, action), Is.Empty);
            Assert.That(GetBodyTypeViolations(controller, action), Is.Empty);
        });
    }

    [TestCase(nameof(ResponseController.WithoutType), 400, "System.Void")]
    [TestCase(nameof(ResponseController.WrongType), 401, "System.String")]
    [TestCase(nameof(ResponseController.WrongGenericType), 418, "System.String")]
    public void InvalidBodyType_ShouldReport_ExactActionAndStatus(string actionName, int statusCode, string declaredType)
    {
        var controller = typeof(ResponseController);
        var action = controller.GetMethod(actionName)!;
        var violations = GetBodyTypeViolations(controller, action);
        string[] expected =
        [
            $"ResponseController.{actionName}: HTTP {statusCode} must declare ProblemDetails (declared: {declaredType})."
        ];

        Assert.That(violations, Is.EquivalentTo(expected));
        TestContext.Out.WriteLine(string.Join(Environment.NewLine, violations));
    }

    [Test]
    public void MissingResponses_ShouldReport_EveryMissingStatus()
    {
        var controller = typeof(RoleController);
        var action = controller.GetMethod(nameof(RoleController.Restricted))!;
        string[] expected =
        [
            "RoleController.Restricted: missing HTTP 401.",
            "RoleController.Restricted: missing HTTP 403."
        ];

        Assert.That(GetMissingResponses(controller, action), Is.EquivalentTo(expected));
    }

    [Test]
    public void ActionDiscovery_ShouldInclude_InheritedActionsButNotHelpersOrFrameworkMethods()
    {
        var controller = typeof(InheritedController);
        var actions = GetActions(controller);
        string[] expected =
        [
            nameof(InheritedController.InheritedAction),
            nameof(InheritedController.OwnAction)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(actions.Select(x => x.Name), Is.EquivalentTo(expected));
            Assert.That(controller.Assembly, Is.Not.EqualTo(typeof(HQSCare.Api.AssemblyMarker).Assembly),
                "Sample controllers must stay outside the Api assembly.");
        });

        foreach (var action in actions)
        {
            Assert.Multiple(() =>
            {
                Assert.That(GetMissingResponses(controller, action), Is.Empty);
                Assert.That(GetBodyTypeViolations(controller, action), Is.Empty);
            });
        }
    }

    private static (Type Controller, MethodInfo Action)[] GetApiActions() =>
        typeof(HQSCare.Api.AssemblyMarker).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters
                && typeof(ControllerBase).IsAssignableFrom(t)
                && !t.IsDefined(typeof(NonControllerAttribute), inherit: true))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .SelectMany(t => GetActions(t).Select(action => (t, action)))
            .ToArray();

    private static MethodInfo[] GetActions(Type controller) =>
        controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => !method.IsSpecialName && !method.IsGenericMethod && !method.IsAbstract
                && !method.IsDefined(typeof(NonActionAttribute), inherit: true)
                && method.GetBaseDefinition().DeclaringType != typeof(object)
                && method.GetBaseDefinition().DeclaringType != typeof(ControllerBase)
                && method.GetBaseDefinition().DeclaringType != typeof(Controller))
            .OrderBy(method => method.Name, StringComparer.Ordinal)
            .ToArray();

    private static object[] GetMetadata(Type controller, MethodInfo action) =>
        [.. controller.GetCustomAttributes(inherit: true), .. action.GetCustomAttributes(inherit: true)];

    private static bool RequiresAuthorization(object[] metadata) =>
        metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any();

    private static HashSet<int> GetRequiredStatusCodes(Type controller, MethodInfo action)
    {
        var metadata = GetMetadata(controller, action);
        var codes = new HashSet<int>();
        if (RequiresAuthorization(metadata))
        {
            codes.Add(StatusCodes.Status401Unauthorized);
            if (metadata.OfType<IAuthorizeData>().Any(x =>
                !string.IsNullOrWhiteSpace(x.Roles) || !string.IsNullOrWhiteSpace(x.Policy)))
            {
                codes.Add(StatusCodes.Status403Forbidden);
            }
        }

        if (action.GetParameters().Any(RequiresBadRequest))
        {
            codes.Add(StatusCodes.Status400BadRequest);
        }

        if (metadata.OfType<EnableRateLimitingAttribute>().Any())
        {
            codes.Add(StatusCodes.Status429TooManyRequests);
        }

        return codes;
    }

    private static bool RequiresBadRequest(ParameterInfo parameter)
    {
        if (parameter.ParameterType == typeof(CancellationToken))
        {
            return false;
        }

        var source = parameter.GetCustomAttributes(inherit: true)
            .OfType<IBindingSourceMetadata>()
            .Select(x => x.BindingSource)
            .FirstOrDefault(x => x is not null);
        var isComplex = new EmptyModelMetadataProvider().GetMetadataForType(parameter.ParameterType).IsComplexType;

        return BindingSource.Body.Equals(source)
            || (isComplex && (source is null || BindingSource.Query.Equals(source)));
    }

    private static ProducesResponseTypeAttribute[] GetErrorResponses(Type controller, MethodInfo action) =>
        GetMetadata(controller, action).OfType<ProducesResponseTypeAttribute>()
            .Where(response => response.StatusCode is >= 400 and < 500)
            .OrderBy(response => response.StatusCode)
            .ToArray();

    private static string[] GetMissingResponses(Type controller, MethodInfo action) =>
        GetRequiredStatusCodes(controller, action)
            .Except(GetErrorResponses(controller, action).Select(response => response.StatusCode))
            .Order()
            .Select(code => $"{controller.Name}.{action.Name}: missing HTTP {code}.")
            .ToArray();

    private static string[] GetBodyTypeViolations(Type controller, MethodInfo action) =>
        GetErrorResponses(controller, action)
            .Where(response => response.Type != typeof(ProblemDetails))
            .Select(response => $"{controller.Name}.{action.Name}: HTTP {response.StatusCode} must declare ProblemDetails "
                + $"(declared: {response.Type?.FullName ?? "(unspecified)"}).")
            .ToArray();

    // These controllers exercise metadata branches without adding endpoints to the Api assembly.
    [Authorize(Roles = "Reader")]
    private sealed class RoleController : ControllerBase
    {
        [AllowAnonymous]
        public OkResult Anonymous() => Ok();

        public OkResult Restricted() => Ok();
    }

    [AllowAnonymous]
    private sealed class AnonymousController : ControllerBase
    {
        [Authorize]
        public OkResult Authorized() => Ok();
    }

    private sealed class AuthenticationController : ControllerBase
    {
        [Authorize]
        public OkResult Authenticated() => Ok();

        [Authorize(Policy = "ReadAccess")]
        public OkResult PolicyProtected() => Ok();

        [CustomAuthorize(Policy = "ReadAccess")]
        public OkResult CustomPolicy() => Ok();

        [CustomAuthorize(Roles = "Reader")]
        public OkResult CustomRole() => Ok();

        [CustomAuthorize(Roles = "Reader")]
        [CustomAllowAnonymous]
        public OkResult CustomAnonymous() => Ok();

        [EnableRateLimiting("sample")]
        public OkResult RateLimited() => Ok();
    }

    private sealed class BindingController : ControllerBase
    {
        public OkObjectResult QueryNumber([FromQuery] int value) => Ok(value);
        public OkObjectResult QueryGuid([FromQuery] Guid value) => Ok(value);
        public OkObjectResult QueryString([FromQuery] string value) => Ok(value);
        public OkObjectResult QueryModel([FromQuery] SampleRequest request) => Ok(request);
        public OkObjectResult ExplicitBody([FromBody] SampleRequest request) => Ok(request);
        public OkObjectResult InferredBody(SampleRequest request) => Ok(request);
        public OkObjectResult CancellationOnly(CancellationToken cancellationToken) => Ok(cancellationToken.IsCancellationRequested);
        public OkObjectResult ServiceModel([FromServices] SampleRequest service) => Ok(service);
    }

    [EnableRateLimiting("sample")]
    private sealed class RateLimitedController : ControllerBase
    {
        public OkResult First() => Ok();
        public OkResult Second() => Ok();
    }

    private sealed class ResponseController : ControllerBase
    {
        [Authorize]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
        [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
        public OkObjectResult GenericResponses(SampleRequest request) => Ok(request);

        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public OkResult WithoutType() => Ok();

        [ProducesResponseType(typeof(string), StatusCodes.Status401Unauthorized)]
        public OkResult WrongType() => Ok();

        [ProducesResponseType<string>(StatusCodes.Status418ImATeapot)]
        public OkResult WrongGenericType() => Ok();
    }

    [Authorize(Roles = "Reader")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    private abstract class SampleBaseController : ControllerBase
    {
        public OkResult InheritedAction() => Ok();

        [NonAction]
        public OkResult Helper() => Ok();
    }

    private sealed class InheritedController : SampleBaseController
    {
        public OkResult OwnAction() => Ok();
        public OkObjectResult GenericHelper<T>() => Ok(typeof(T).Name);
    }

    private sealed record SampleRequest(string Value);

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    private sealed class CustomAuthorizeAttribute : Attribute, IAuthorizeData
    {
        public string? Policy { get; set; }
        public string? Roles { get; set; }
        public string? AuthenticationSchemes { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
    private sealed class CustomAllowAnonymousAttribute : Attribute, IAllowAnonymous;
}
