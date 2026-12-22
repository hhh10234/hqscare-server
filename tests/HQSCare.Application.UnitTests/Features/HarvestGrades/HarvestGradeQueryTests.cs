using FluentValidation.TestHelper;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrades;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.UnitTests.Features.HarvestGrades;

[TestFixture]
public class HarvestGradeQueryTests
{
    private Guid _owner;
    private Guid _orchardId;
    private Guid _varietyId;
    private Guid _gradeId;

    private FakeCurrentUser _currentUser = null!;
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeHarvestGradeQueries _gradeQueries = null!;

    private GetHarvestGradesQueryHandler _listHandler = null!;
    private GetHarvestGradeQueryHandler _detailHandler = null!;
    private GetHarvestGradesQueryValidator _listValidator = null!;
    private GetHarvestGradeQueryValidator _detailValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();
        _gradeId = Guid.NewGuid();

        _currentUser = new FakeCurrentUser(_owner);
        _orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = true };
        _varietyQueries = new FakeVarietyQueries();
        _varietyQueries.Varieties[_varietyId] = new VarietyResponse(
            _varietyId,
            Guid.NewGuid(),
            "Mango",
            "Cat Hoa Loc",
            null,
            MasterDataStatus.Active,
            []);

        _gradeQueries = new FakeHarvestGradeQueries();

        _listHandler = new GetHarvestGradesQueryHandler(_orchardQueries, _varietyQueries, _gradeQueries, _currentUser);
        _detailHandler = new GetHarvestGradeQueryHandler(_orchardQueries, _varietyQueries, _gradeQueries, _currentUser);
        _listValidator = new GetHarvestGradesQueryValidator();
        _detailValidator = new GetHarvestGradeQueryValidator();
    }

    [Test]
    public async Task GetList_OwnedOrchard_ReturnsGradesAndPassesFilters()
    {
        var expectedDto = new HarvestGradeResponse(Guid.NewGuid(), _varietyId, "Grade A", 1, null, HarvestGradeStatus.Active, false, new byte[8]);
        _gradeQueries.ListResult = [expectedDto];

        var query = new GetHarvestGradesQuery(_orchardId, _varietyId, HarvestGradeStatus.Active);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(_gradeQueries.ListResult));
            Assert.That(_gradeQueries.LastListArgs, Is.EqualTo((_orchardId, _varietyId, (HarvestGradeStatus?)HarvestGradeStatus.Active)));
            Assert.That(_orchardQueries.LastOwnershipCheckOwnerId, Is.EqualTo(_owner));
        });
    }

    [Test]
    public async Task GetList_NoStatusFilter_PassesNull()
    {
        var query = new GetHarvestGradesQuery(_orchardId, _varietyId, null);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_gradeQueries.LastListArgs?.Status, Is.Null);
    }

    [Test]
    public async Task GetList_OrchardNotOwned_ReturnsMemberOrchardNotFound()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetHarvestGradesQuery(_orchardId, _varietyId);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchardId).Code));
            Assert.That(_gradeQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetList_VarietyMissing_ReturnsVarietyNotFound()
    {
        var missingVarietyId = Guid.NewGuid();
        var query = new GetHarvestGradesQuery(_orchardId, missingVarietyId);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId).Code));
            Assert.That(_gradeQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetList_InactiveVariety_ReturnsGrades()
    {
        var inactiveVarietyId = Guid.NewGuid();
        _varietyQueries.Varieties[inactiveVarietyId] = new VarietyResponse(
            inactiveVarietyId,
            Guid.NewGuid(),
            "Mango",
            "Cat Inactive",
            null,
            MasterDataStatus.Inactive,
            []);

        var expectedDto = new HarvestGradeResponse(Guid.NewGuid(), inactiveVarietyId, "Grade A", 1, null, HarvestGradeStatus.Active, false, new byte[8]);
        _gradeQueries.ListResult = [expectedDto];

        var query = new GetHarvestGradesQuery(_orchardId, inactiveVarietyId);
        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(_gradeQueries.ListResult));
            Assert.That(_gradeQueries.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetById_Found_ReturnsGrade()
    {
        var expectedDto = new HarvestGradeResponse(_gradeId, _varietyId, "Grade A", 1, null, HarvestGradeStatus.Active, false, new byte[8]);
        _gradeQueries.DetailResult = expectedDto;

        var query = new GetHarvestGradeQuery(_orchardId, _varietyId, _gradeId);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(expectedDto));
            Assert.That(_gradeQueries.LastDetailArgs, Is.EqualTo((_orchardId, _varietyId, _gradeId)));
        });
    }

    [Test]
    public async Task GetById_Missing_ReturnsHarvestGradeNotFound()
    {
        _gradeQueries.DetailResult = null;

        var query = new GetHarvestGradeQuery(_orchardId, _varietyId, _gradeId);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.NotFound(_gradeId).Code));
    }

    [Test]
    public async Task GetById_OrchardNotOwned_ReturnsMemberOrchardNotFound()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;

        var query = new GetHarvestGradeQuery(_orchardId, _varietyId, _gradeId);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchardId).Code));
            Assert.That(_gradeQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetById_VarietyMissing_ReturnsVarietyNotFound()
    {
        var missingVarietyId = Guid.NewGuid();

        var query = new GetHarvestGradeQuery(_orchardId, missingVarietyId, _gradeId);
        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId).Code));
            Assert.That(_gradeQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public void ListValidator_ValidQuery_HasNoErrors()
    {
        var withStatus = new GetHarvestGradesQuery(_orchardId, _varietyId, HarvestGradeStatus.Active);
        var withoutStatus = new GetHarvestGradesQuery(_orchardId, _varietyId, null);

        var resultWithStatus = _listValidator.TestValidate(withStatus);
        var resultWithoutStatus = _listValidator.TestValidate(withoutStatus);

        Assert.Multiple(() =>
        {
            resultWithStatus.ShouldNotHaveAnyValidationErrors();
            resultWithoutStatus.ShouldNotHaveAnyValidationErrors();
        });
    }

    [Test]
    public void ListValidator_EmptyIds_HaveRequiredCodes()
    {
        var emptyQuery = new GetHarvestGradesQuery(Guid.Empty, Guid.Empty);
        var result = _listValidator.TestValidate(emptyQuery);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void ListValidator_UndefinedStatus_HasStatusInvalidValue()
    {
        var query = new GetHarvestGradesQuery(_orchardId, _varietyId, (HarvestGradeStatus)99);
        var result = _listValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(HarvestGradeValidationCodes.StatusInvalidValue);
    }

    [Test]
    public void DetailValidator_EmptyIds_HaveRequiredCodes()
    {
        var emptyQuery = new GetHarvestGradeQuery(Guid.Empty, Guid.Empty, Guid.Empty);
        var result = _detailValidator.TestValidate(emptyQuery);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.GradeId)
            .WithErrorCode(HarvestGradeValidationCodes.IdRequired);
    }
}
