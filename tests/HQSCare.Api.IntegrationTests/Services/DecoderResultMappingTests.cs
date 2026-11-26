using HQSCare.Api.Extensions;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

/// <summary>
/// In-process Api integration seam tests verifying <c>HQSCare.Api.Extensions.ResultExtensions.ToActionResult</c>
/// mapping rules for Gói 3 decoder error catalog entries:
/// - <see cref="StorageErrors.DecoderBusy"/> maps to HTTP 503 Service Unavailable (SPEC §3.3 ERR-25)
/// - <see cref="CareTaskErrors.PhotoAttachment.DecodeFailed"/> maps to HTTP 400 Bad Request via Error.Validation (SPEC §3.3 ERR-13)
/// - <see cref="CareTaskErrors.PhotoAttachment.DecodeTimeout"/> maps to HTTP 400 Bad Request via Error.Validation (SPEC §3.3 ERR-13)
/// Mapped to Report-5.2_Integration-Test case IT-DEC-001 (Variants 1..3).
/// In-process seam evaluation; zero SQL/TestServer wire requirements.
/// </summary>
[TestFixture]
public class DecoderResultMappingTests
{
    private DefaultHttpContext _httpContext = null!;

    [SetUp]
    public void SetUp()
    {
        _httpContext = new DefaultHttpContext
        {
            TraceIdentifier = $"trace-{Guid.NewGuid():N}"
        };
    }

    #region IT-DEC-001 Var 1: Storage.DecoderBusy -> HTTP 503 Service Unavailable

    /// <summary>
    /// IT-DEC-001 (Var 1): Storage.DecoderBusy maps to HTTP 503 Service Unavailable with ProblemDetails.
    /// SPEC §3.3 ERR-25, ADR-003, ADR-014.
    /// </summary>
    [Test]
    public void ToActionResult_WhenDecoderBusy_ShouldReturn503ObjectResultWithProblemDetails()
    {
        // Arrange
        var result = Result.Failure(StorageErrors.DecoderBusy);

        // Act
        var actionResult = result.ToActionResult(_httpContext);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actionResult, Is.TypeOf<ObjectResult>());
            var objectResult = (ObjectResult)actionResult;
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status503ServiceUnavailable),
                "Storage.DecoderBusy must be mapped to HTTP 503 Service Unavailable.");

            var problem = objectResult.Value as ProblemDetails;
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo(StatusCodes.Status503ServiceUnavailable));
            Assert.That(problem.Extensions["errorCode"]?.ToString(), Is.EqualTo("Storage.DecoderBusy"),
                "ProblemDetails must contain canonical Storage.DecoderBusy errorCode.");
            Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True,
                "ProblemDetails must include traceId for correlation.");
            Assert.That(problem.Extensions["traceId"]?.ToString(), Is.EqualTo(_httpContext.TraceIdentifier));
        });
    }

    #endregion

    #region IT-DEC-001 Var 2: CareTask.PhotoAttachment.DecodeFailed -> HTTP 400 Bad Request

    /// <summary>
    /// IT-DEC-001 (Var 2): CareTask.PhotoAttachment.DecodeFailed uses Error.Validation and maps to HTTP 400 Bad Request.
    /// SPEC §3.3 ERR-13, ADR-003, ADR-014, ADR-017.
    /// </summary>
    [Test]
    public void ToActionResult_WhenDecodeFailed_ShouldReturn400ObjectResultWithProblemDetails()
    {
        // Arrange: DecodeFailed factory must use Error.Validation per ERR-13
        var result = Result.Failure(CareTaskErrors.PhotoAttachment.DecodeFailed);

        // Act
        var actionResult = result.ToActionResult(_httpContext);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actionResult, Is.TypeOf<ObjectResult>());
            var objectResult = (ObjectResult)actionResult;
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest),
                "CareTask.PhotoAttachment.DecodeFailed must be mapped to HTTP 400 Bad Request.");

            var problem = objectResult.Value as ProblemDetails;
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo(StatusCodes.Status400BadRequest));
            Assert.That(problem.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "ProblemDetails must contain canonical CareTask.PhotoAttachment.DecodeFailed errorCode.");
            Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
            Assert.That(problem.Extensions["traceId"]?.ToString(), Is.EqualTo(_httpContext.TraceIdentifier));
        });
    }

    #endregion

    #region IT-DEC-001 Var 3: CareTask.PhotoAttachment.DecodeTimeout -> HTTP 400 Bad Request

    /// <summary>
    /// IT-DEC-001 (Var 3): CareTask.PhotoAttachment.DecodeTimeout uses Error.Validation and maps to HTTP 400 Bad Request.
    /// SPEC §3.3 ERR-13, ADR-003, ADR-014, ADR-017.
    /// </summary>
    [Test]
    public void ToActionResult_WhenDecodeTimeout_ShouldReturn400ObjectResultWithProblemDetails()
    {
        // Arrange: DecodeTimeout factory must use Error.Validation per ERR-13
        var result = Result.Failure(CareTaskErrors.PhotoAttachment.DecodeTimeout);

        // Act
        var actionResult = result.ToActionResult(_httpContext);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actionResult, Is.TypeOf<ObjectResult>());
            var objectResult = (ObjectResult)actionResult;
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest),
                "CareTask.PhotoAttachment.DecodeTimeout must be mapped to HTTP 400 Bad Request.");

            var problem = objectResult.Value as ProblemDetails;
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo(StatusCodes.Status400BadRequest));
            Assert.That(problem.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.PhotoAttachment.DecodeTimeout"),
                "ProblemDetails must contain canonical CareTask.PhotoAttachment.DecodeTimeout errorCode.");
            Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
            Assert.That(problem.Extensions["traceId"]?.ToString(), Is.EqualTo(_httpContext.TraceIdentifier));
        });
    }

    #endregion

    #region ResultExtensions Regression & Specificity Guards

    /// <summary>
    /// Regression Guard: Generic Error.Failure preserves HTTP 500 InternalServerError
    /// and does not elevate to 503.
    /// </summary>
    [Test]
    public void ToActionResult_WhenGenericFailureError_ShouldPreserve500InternalServerError()
    {
        // Arrange
        var genericFailure = Error.Failure("Generic.SystemFailure", "Internal error occurred.");
        var result = Result.Failure(genericFailure);

        // Act
        var actionResult = result.ToActionResult(_httpContext);

        // Assert
        Assert.Multiple(() =>
        {
            var objectResult = (ObjectResult)actionResult;
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError),
                "Non-whitelisted Error.Failure must remain HTTP 500.");
        });
    }

    /// <summary>
    /// Type Specificity Guard: Error with code 'Storage.DecoderBusy' but constructed as Error.Validation
    /// must produce HTTP 400 BadRequest and NOT 503 ServiceUnavailable.
    /// </summary>
    [Test]
    public void ToActionResult_WhenDecoderBusyAsValidationError_ShouldNotElevateTo503()
    {
        // Arrange
        var mismatchedError = Error.Validation("Storage.DecoderBusy", "Mismatched validation error.");
        var result = Result.Failure(mismatchedError);

        // Act
        var actionResult = result.ToActionResult(_httpContext);

        // Assert
        Assert.Multiple(() =>
        {
            var objectResult = (ObjectResult)actionResult;
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest),
                "ErrorType.Validation must not be elevated to 503 regardless of code name.");
        });
    }

    #endregion
}
