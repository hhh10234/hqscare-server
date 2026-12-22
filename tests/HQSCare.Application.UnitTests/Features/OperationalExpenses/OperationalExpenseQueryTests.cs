using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OperationalExpenses;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpense;
using HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpenses;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Application.UnitTests.Features.OperationalExpenses;

[TestFixture]
public class OperationalExpenseQueryTests
{
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeOperationalExpenseQueries _expenseQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private Guid _ownerId;
    private Guid _orchardId;
    private Guid _expenseId;

    private GetOperationalExpensesQueryHandler _listHandler = null!;
    private GetOperationalExpenseQueryHandler _detailHandler = null!;
    private GetOperationalExpensesQueryValidator _listValidator = null!;
    private GetOperationalExpenseQueryValidator _detailValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _expenseId = Guid.NewGuid();

        _orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = true };
        _expenseQueries = new FakeOperationalExpenseQueries();
        _currentUser = new FakeCurrentUser(_ownerId);

        _listHandler = new GetOperationalExpensesQueryHandler(_orchardQueries, _expenseQueries, _currentUser);
        _detailHandler = new GetOperationalExpenseQueryHandler(_orchardQueries, _expenseQueries, _currentUser);
        _listValidator = new GetOperationalExpensesQueryValidator();
        _detailValidator = new GetOperationalExpenseQueryValidator();
    }

    [Test]
    public async Task GetList_OrchardNotOwned_ReturnsMemberOrchardNotFoundWithoutQuerying()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetOperationalExpensesQuery(_orchardId);

        var result = await _listHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchardId).Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_expenseQueries.GetPagedCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetList_OwnedOrchard_PassesFiltersPagingAndCancellation()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var expectedDto = new OperationalExpenseResponse(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 15),
            500000m,
            ExpenseCategory.EquipmentRental,
            "Equipment rental note",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            [1, 2, 3]);
        var expectedPage = new PaginatedList<OperationalExpenseResponse>([expectedDto], 1, 2, 50);
        _expenseQueries.PagedResult = expectedPage;

        var query = new GetOperationalExpensesQuery(
            _orchardId,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            ExpenseCategory.EquipmentRental,
            2,
            50);

        var result = await _listHandler.Handle(query, token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedPage));
            Assert.That(_expenseQueries.GetPagedCallCount, Is.EqualTo(1));
            Assert.That(_expenseQueries.LastOrchardId, Is.EqualTo(_orchardId));
            Assert.That(_expenseQueries.LastFromDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
            Assert.That(_expenseQueries.LastToDate, Is.EqualTo(new DateOnly(2026, 11, 30)));
            Assert.That(_expenseQueries.LastCategory, Is.EqualTo(ExpenseCategory.EquipmentRental));
            Assert.That(_expenseQueries.LastPageNumber, Is.EqualTo(2));
            Assert.That(_expenseQueries.LastPageSize, Is.EqualTo(50));
            Assert.That(_expenseQueries.LastCt, Is.EqualTo(token));
        });
    }

    [Test]
    public async Task GetById_OrchardNotOwned_ReturnsMemberOrchardNotFoundWithoutQuerying()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetOperationalExpenseQuery(_orchardId, _expenseId);

        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchardId).Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_expenseQueries.GetByIdCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetById_ExpenseMissing_ReturnsOperationalExpenseNotFound()
    {
        _expenseQueries.DetailResult = null;
        var query = new GetOperationalExpenseQuery(_orchardId, _expenseId);

        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(OperationalExpenseErrors.NotFound(_expenseId).Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_expenseQueries.GetByIdCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetById_ExpenseFound_ReturnsDto()
    {
        var expectedDto = new OperationalExpenseResponse(
            _expenseId,
            new DateOnly(2026, 11, 11),
            100000m,
            ExpenseCategory.Transport,
            "Transport note",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            [1, 2, 3]);
        _expenseQueries.DetailResult = expectedDto;
        var query = new GetOperationalExpenseQuery(_orchardId, _expenseId);

        var result = await _detailHandler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedDto));
            Assert.That(_expenseQueries.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_expenseQueries.LastOrchardId, Is.EqualTo(_orchardId));
            Assert.That(_expenseQueries.LastExpenseId, Is.EqualTo(_expenseId));
        });
    }

    [Test]
    public void ListValidator_DefaultQuery_HasNoErrors()
    {
        var query = new GetOperationalExpensesQuery(Guid.NewGuid());
        var result = _listValidator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void ListValidator_EmptyOrchardId_ReturnsOrchardIdRequired()
    {
        var query = new GetOperationalExpensesQuery(Guid.Empty);
        var result = _listValidator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void ListValidator_PageNumberOrSizeOutOfRange_ReturnsCommonCodes()
    {
        var pageNumberZero = new GetOperationalExpensesQuery(Guid.NewGuid(), PageNumber: 0);
        _listValidator.TestValidate(pageNumberZero)
            .ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);

        var pageSizeZero = new GetOperationalExpensesQuery(Guid.NewGuid(), PageSize: 0);
        _listValidator.TestValidate(pageSizeZero)
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);

        var pageSizeTooBig = new GetOperationalExpensesQuery(Guid.NewGuid(), PageSize: 101);
        _listValidator.TestValidate(pageSizeTooBig)
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void ListValidator_PageOffsetOverflow_ReturnsPageNumberOutOfRange()
    {
        var query = new GetOperationalExpensesQuery(Guid.NewGuid(), PageNumber: int.MaxValue, PageSize: 100);
        _listValidator.TestValidate(query)
            .ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [Test]
    public void ListValidator_DatesOutOfRange_ReturnDateCodes()
    {
        var fromTooEarly = new GetOperationalExpensesQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(1999, 12, 31));
        var fromResult = _listValidator.TestValidate(fromTooEarly);
        fromResult.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(OperationalExpenseValidationCodes.FromDateOutOfRange);
        fromResult.ShouldNotHaveValidationErrorFor(x => x.ToDate);

        var toTooLate = new GetOperationalExpensesQuery(
            Guid.NewGuid(),
            ToDate: new DateOnly(2101, 1, 1));
        var toResult = _listValidator.TestValidate(toTooLate);
        toResult.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(OperationalExpenseValidationCodes.ToDateOutOfRange);
        toResult.ShouldNotHaveValidationErrorFor(x => x.FromDate);

        var bothOutOfRange = new GetOperationalExpensesQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(1999, 12, 31),
            ToDate: new DateOnly(2101, 1, 1));
        var bothResult = _listValidator.TestValidate(bothOutOfRange);
        bothResult.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(OperationalExpenseValidationCodes.FromDateOutOfRange);
        bothResult.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(OperationalExpenseValidationCodes.ToDateOutOfRange);
        Assert.That(bothResult.Errors.Any(e => e.ErrorCode == OperationalExpenseValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [Test]
    public void ListValidator_ToDateBeforeFromDate_ReturnsBeforeFromDate()
    {
        var queryBefore = new GetOperationalExpensesQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 10),
            ToDate: new DateOnly(2026, 11, 9));
        var beforeResult = _listValidator.TestValidate(queryBefore);
        beforeResult.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(OperationalExpenseValidationCodes.ToDateBeforeFromDate);

        var querySameDay = new GetOperationalExpensesQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 10),
            ToDate: new DateOnly(2026, 11, 10));
        var sameDayResult = _listValidator.TestValidate(querySameDay);
        sameDayResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void ListValidator_UndefinedCategory_ReturnsCategoryInvalidValue()
    {
        var query = new GetOperationalExpensesQuery(Guid.NewGuid(), Category: (ExpenseCategory)99);
        var result = _listValidator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue);
    }

    [Test]
    public void DetailValidator_EmptyIds_ReturnRequiredCodes()
    {
        var emptyOrchard = new GetOperationalExpenseQuery(Guid.Empty, Guid.NewGuid());
        _detailValidator.TestValidate(emptyOrchard)
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired);

        var emptyExpense = new GetOperationalExpenseQuery(Guid.NewGuid(), Guid.Empty);
        _detailValidator.TestValidate(emptyExpense)
            .ShouldHaveValidationErrorFor(x => x.ExpenseId)
            .WithErrorCode(OperationalExpenseValidationCodes.IdRequired);
    }

    private sealed class FakeOperationalExpenseQueries : IOperationalExpenseQueries
    {
        public PaginatedList<OperationalExpenseResponse>? PagedResult { get; set; }
        public OperationalExpenseResponse? DetailResult { get; set; }

        public int GetPagedCallCount { get; private set; }
        public int GetByIdCallCount { get; private set; }

        public Guid LastOrchardId { get; private set; }
        public DateOnly? LastFromDate { get; private set; }
        public DateOnly? LastToDate { get; private set; }
        public ExpenseCategory? LastCategory { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public Guid LastExpenseId { get; private set; }
        public CancellationToken LastCt { get; private set; }

        public Task<PaginatedList<OperationalExpenseResponse>> GetPagedAsync(
            Guid orchardId,
            DateOnly? fromDate,
            DateOnly? toDate,
            ExpenseCategory? category,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
        {
            GetPagedCallCount++;
            LastOrchardId = orchardId;
            LastFromDate = fromDate;
            LastToDate = toDate;
            LastCategory = category;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            LastCt = ct;

            return Task.FromResult(PagedResult ?? new PaginatedList<OperationalExpenseResponse>([], 0, pageNumber, pageSize));
        }

        public Task<OperationalExpenseResponse?> GetByIdAsync(
            Guid orchardId,
            Guid expenseId,
            CancellationToken ct = default)
        {
            GetByIdCallCount++;
            LastOrchardId = orchardId;
            LastExpenseId = expenseId;
            LastCt = ct;

            return Task.FromResult(DetailResult);
        }
    }
}
