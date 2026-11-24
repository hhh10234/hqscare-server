using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class HarvestGradeEntityTests
{
    private static readonly Guid _orchardId = Guid.NewGuid();
    private static readonly Guid _varietyId = Guid.NewGuid();

    [Test]
    public void Create_ValidParameters_ShouldInitializeWithActiveStatus()
    {
        var result = HarvestGrade.Create(
            _orchardId,
            _varietyId,
            "Hang 1",
            1,
            "Trai dep loai 1");

        Assert.That(result.IsSuccess, Is.True);
        var grade = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(grade.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(grade.MemberOrchardId, Is.EqualTo(_orchardId));
            Assert.That(grade.VarietyId, Is.EqualTo(_varietyId));
            Assert.That(grade.GradeName, Is.EqualTo("Hang 1"));
            Assert.That(grade.GradeOrder, Is.EqualTo(1));
            Assert.That(grade.Description, Is.EqualTo("Trai dep loai 1"));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Create_NonPositiveOrder_ShouldReturnInvalidOrder(int order)
    {
        var result = HarvestGrade.Create(_orchardId, _varietyId, "Hang 1", order);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.InvalidOrderCode));
    }

    [Test]
    public void Retire_ShouldTransitionStatusToRetired()
    {
        var grade = HarvestGrade.Create(_orchardId, _varietyId, "Hang 1", 1).Value;

        var result = grade.Retire();

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
    }

    [Test]
    public void Retire_WhenAlreadyRetired_ShouldReturnAlreadyRetiredAndKeepStatus()
    {
        var createResult = HarvestGrade.Create(_orchardId, _varietyId, "Hang 1", 1);
        Assert.That(createResult.IsSuccess, Is.True);
        var grade = createResult.Value;

        var firstRetireResult = grade.Retire();
        Assert.That(firstRetireResult.IsSuccess, Is.True);

        var secondRetireResult = grade.Retire();

        Assert.Multiple(() =>
        {
            Assert.That(secondRetireResult.IsFailure, Is.True);
            Assert.That(secondRetireResult.Error, Is.EqualTo(HarvestGradeErrors.AlreadyRetired));
            Assert.That(secondRetireResult.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
        });
    }

    [Test]
    public void Activate_WhenAlreadyRetired_ShouldReturnInvalidStatusTransition()
    {
        var grade = HarvestGrade.Create(_orchardId, _varietyId, "Hang 1", 1).Value;
        Assert.That(grade.Retire().IsSuccess, Is.True);

        var result = grade.Activate();

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.InvalidStatusTransitionCode));
    }
}
