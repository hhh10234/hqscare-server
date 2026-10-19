using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Queries.GetUsersPaged;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class GetUsersPagedQueryValidatorTests
{
    private GetUsersPagedQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetUsersPagedQueryValidator();
    }

    [Test]
    public void Validate_WhenOffsetOverflowsToSmallPositive_ReturnsPageNumberOutOfRange()
    {
        // Arrange: pageNumber=42_949_674, pageSize=100 -> offset mathematically 4_294_967_300, overflows to 4 in unchecked 32-bit int
        var query = new GetUsersPagedQuery(
            PageNumber: 42_949_674,
            PageSize: 100);

        // Act
        var result = _validator.Validate(query);

        // Assert: On old code, IsValid is true because only PageNumber >= 1 and PageSize 1..100 were checked
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            var failure = result.Errors.FirstOrDefault(e => e.PropertyName == nameof(GetUsersPagedQuery.PageNumber));
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure!.ErrorCode, Is.EqualTo(CommonValidationCodes.PageNumberOutOfRange));
            Assert.That(failure.ErrorMessage, Is.EqualTo("Page number is too large for the specified page size."));
        });
    }

    [Test]
    public void Validate_WhenOffsetOverflowsToNegative_ReturnsPageNumberOutOfRange()
    {
        // Arrange: pageNumber=21_474_838, pageSize=100 -> offset mathematically 2_147_483_700 > int.MaxValue, overflows to negative in unchecked 32-bit int
        var query = new GetUsersPagedQuery(
            PageNumber: 21_474_838,
            PageSize: 100);

        // Act
        var result = _validator.Validate(query);

        // Assert: On old code, IsValid is true because only PageNumber >= 1 and PageSize 1..100 were checked
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            var failure = result.Errors.FirstOrDefault(e => e.PropertyName == nameof(GetUsersPagedQuery.PageNumber));
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure!.ErrorCode, Is.EqualTo(CommonValidationCodes.PageNumberOutOfRange));
            Assert.That(failure.ErrorMessage, Is.EqualTo("Page number is too large for the specified page size."));
        });
    }

    [Test]
    public void Validate_WhenNearBoundaryValidOffset_ReturnsValid()
    {
        // Arrange: pageNumber=21_474_837, pageSize=100 -> offset = 2_147_483_600 <= int.MaxValue
        var query = new GetUsersPagedQuery(
            PageNumber: 21_474_837,
            PageSize: 100);

        // Act
        var result = _validator.Validate(query);

        // Assert
        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void Validate_WhenMaxIntPageNumber_ReturnsPageNumberOutOfRange()
    {
        // Arrange: pageNumber=int.MaxValue, pageSize=100 -> offset far exceeds int.MaxValue
        var query = new GetUsersPagedQuery(
            PageNumber: int.MaxValue,
            PageSize: 100);

        // Act
        var result = _validator.Validate(query);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            var failure = result.Errors.FirstOrDefault(e => e.PropertyName == nameof(GetUsersPagedQuery.PageNumber));
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure!.ErrorCode, Is.EqualTo(CommonValidationCodes.PageNumberOutOfRange));
        });
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    [TestCase(10, 20)]
    public void Validate_WhenNormalPagination_ReturnsValid(int pageNumber, int pageSize)
    {
        // Arrange
        var query = new GetUsersPagedQuery(
            PageNumber: pageNumber,
            PageSize: pageSize);

        // Act
        var result = _validator.Validate(query);

        // Assert
        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void Validate_WhenPageNumberZero_ReturnsPageNumberOutOfRange()
    {
        // Arrange
        var query = new GetUsersPagedQuery(
            PageNumber: 0,
            PageSize: 10);

        // Act
        var result = _validator.Validate(query);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            var failure = result.Errors.FirstOrDefault(e => e.PropertyName == nameof(GetUsersPagedQuery.PageNumber));
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure!.ErrorCode, Is.EqualTo(CommonValidationCodes.PageNumberOutOfRange));
            Assert.That(failure.ErrorMessage, Is.EqualTo("Page number must be at least 1."));
        });
    }

    [TestCase(0)]
    [TestCase(101)]
    public void Validate_WhenPageSizeOutOfRange_ReturnsPageSizeOutOfRange(int invalidPageSize)
    {
        // Arrange
        var query = new GetUsersPagedQuery(
            PageNumber: 1,
            PageSize: invalidPageSize);

        // Act
        var result = _validator.Validate(query);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            var failure = result.Errors.FirstOrDefault(e => e.PropertyName == nameof(GetUsersPagedQuery.PageSize));
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure!.ErrorCode, Is.EqualTo(CommonValidationCodes.PageSizeOutOfRange));
            Assert.That(failure.ErrorMessage, Is.EqualTo("Page size must be between 1 and 100."));
        });
    }
}
