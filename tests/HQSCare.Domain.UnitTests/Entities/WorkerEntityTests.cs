using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class WorkerEntityTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 8, 0, 0, TimeSpan.FromHours(7));

    [Test]
    public void Create_WithValidParameters_ShouldSucceed()
    {
        var orchardId = Guid.NewGuid();
        var result = Worker.Create(orchardId, "Nguyen Van A", "0901234567", _now);

        Assert.That(result.IsSuccess, Is.True);
        var worker = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(worker.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(worker.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(worker.Name, Is.EqualTo("Nguyen Van A"));
            Assert.That(worker.PhoneNumber, Is.EqualTo("0901234567"));
            Assert.That(worker.CreatedAt, Is.EqualTo(_now));
        });
    }

    [TestCase("", "0901234567")]
    [TestCase("   ", "0901234567")]
    [TestCase("Nguyen Van A", "")]
    [TestCase("Nguyen Van A", "   ")]
    public void Create_WithEmptyNameOrPhone_ShouldReturnInvalidPhoneError(string name, string phone)
    {
        var result = Worker.Create(Guid.NewGuid(), name, phone, _now);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(WorkerErrors.InvalidPhone));
    }

    [Test]
    public void Create_WithExcessiveLength_ShouldReturnInvalidPhoneError()
    {
        var longName = new string('a', 101);
        var longPhone = new string('1', 21);

        var nameResult = Worker.Create(Guid.NewGuid(), longName, "0901234567", _now);
        Assert.That(nameResult.IsFailure, Is.True);
        Assert.That(nameResult.Error, Is.EqualTo(WorkerErrors.InvalidPhone));

        var phoneResult = Worker.Create(Guid.NewGuid(), "Nguyen Van A", longPhone, _now);
        Assert.That(phoneResult.IsFailure, Is.True);
        Assert.That(phoneResult.Error, Is.EqualTo(WorkerErrors.InvalidPhone));
    }

    [Test]
    public void UpdateDetails_WithValidParameters_ShouldUpdateProperties()
    {
        var worker = Worker.Create(Guid.NewGuid(), "Nguyen Van A", "0901234567", _now).Value;

        var updateResult = worker.UpdateDetails("Nguyen Van B", "0987654321");

        Assert.That(updateResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(worker.Name, Is.EqualTo("Nguyen Van B"));
            Assert.That(worker.PhoneNumber, Is.EqualTo("0987654321"));
        });
    }

    [Test]
    public void UpdateDetails_WithInvalidParameters_ShouldFailAndPreserveOriginalValues()
    {
        var worker = Worker.Create(Guid.NewGuid(), "Nguyen Van A", "0901234567", _now).Value;

        var updateResult = worker.UpdateDetails("", "0987654321");

        Assert.That(updateResult.IsFailure, Is.True);
        Assert.That(updateResult.Error, Is.EqualTo(WorkerErrors.InvalidPhone));
        Assert.That(worker.Name, Is.EqualTo("Nguyen Van A"));
    }
}
