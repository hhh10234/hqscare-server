using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands.UploadCareTaskPhoto;

[TestFixture]
public class UploadCareTaskPhotoCommandValidatorTests
{
    private UploadCareTaskPhotoCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UploadCareTaskPhotoCommandValidator();
    }

    [Test]
    public void Validate_WhenTaskIdIsEmpty_ShouldFailWithTaskIdRequired()
    {
        var command = new UploadCareTaskPhotoCommand(
            TaskId: Guid.Empty,
            FileSource: new StubPhotoUploadStreamSource(),
            IdempotencyKey: null);

        var result = _validator.TestValidate(command);

        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.TaskId)
                .WithErrorCode(CareTaskValidationCodes.TaskIdRequired);
        });
    }

    [Test]
    public void Validate_WhenTaskIdIsValidAndIdempotencyKeyIsNull_ShouldPass()
    {
        var command = new UploadCareTaskPhotoCommand(
            TaskId: Guid.NewGuid(),
            FileSource: new StubPhotoUploadStreamSource(),
            IdempotencyKey: null);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenTaskIdAndMaxLengthIdempotencyKeyAreValid_ShouldPass()
    {
        var command = new UploadCareTaskPhotoCommand(
            TaskId: Guid.NewGuid(),
            FileSource: new StubPhotoUploadStreamSource(),
            IdempotencyKey: new string('k', 64));

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    private sealed class StubPhotoUploadStreamSource : IPhotoUploadStreamSource
    {
        public Task<Result<byte[]>> ReadPrefixAsync(int maxBytes, CancellationToken ct = default) =>
            Task.FromResult(Result.Failure<byte[]>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat));

        public Task<Result<BufferedPhotoStream>> BufferAndHashAsync(CancellationToken ct = default) =>
            Task.FromResult(Result.Failure<BufferedPhotoStream>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat));
    }
}
