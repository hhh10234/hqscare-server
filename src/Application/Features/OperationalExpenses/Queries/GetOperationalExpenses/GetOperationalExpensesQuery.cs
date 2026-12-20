using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpenses;

public sealed record GetOperationalExpensesQuery(
    Guid OrchardId,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    ExpenseCategory? Category = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<OperationalExpenseResponse>>>, IPaginatedQuery;
