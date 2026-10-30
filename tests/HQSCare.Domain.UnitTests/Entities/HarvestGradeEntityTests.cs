using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class HarvestGradeEntityTests
{
    private static readonly Guid OrchardId = Guid.NewGuid();
    private static readonly Guid VarietyId = Guid.NewGuid();

    [Test]
    public void Create_ValidParameters_ShouldInitializeWithActiveStatus()
    {
        var result = HarvestGrade.Create(
            OrchardId,
            VarietyId,
            "Hang 1",
            1,
            "Trai dep loai 1");

        Assert.That(result.IsSuccess, Is.True);
        var grade = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(grade.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(grade.MemberOrchardId, Is.EqualTo(OrchardId));
            Assert.That(grade.VarietyId, Is.EqualTo(VarietyId));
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
        var result = HarvestGrade.Create(OrchardId, VarietyId, "Hang 1", order);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.InvalidOrderCode));
    }

    [Test]
    public void Retire_ShouldTransitionStatusToRetired()
    {
        var grade = HarvestGrade.Create(OrchardId, VarietyId, "Hang 1", 1).Value;

        var result = grade.Retire();

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
    }

    [Test]
    public void Activate_WhenAlreadyRetired_ShouldReturnInvalidStatusTransition()
    {
        var grade = HarvestGrade.Create(OrchardId, VarietyId, "Hang 1", 1).Value;
        grade.Retire();

        var result = grade.Activate();

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.InvalidStatusTransitionCode));
    }
}
