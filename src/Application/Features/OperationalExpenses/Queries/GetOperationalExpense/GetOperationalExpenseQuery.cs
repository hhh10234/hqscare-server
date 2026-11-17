using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpense;

public sealed record GetOperationalExpenseQuery(Guid OrchardId, Guid ExpenseId) : IQuery<Result<OperationalExpenseDto>>;
