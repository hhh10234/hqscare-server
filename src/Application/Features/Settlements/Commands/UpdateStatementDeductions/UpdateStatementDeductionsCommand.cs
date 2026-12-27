using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Commands.UpdateStatementDeductions;

// UC-097 step 3: leaves out input advances and enters other deductions on a draft.
public sealed record UpdateStatementDeductionsCommand(Guid OutputContractId, Guid StatementId, byte[] RowVersion,
    IReadOnlyList<Guid> ExcludedInputHandoverLineIds, IReadOnlyList<OtherDeductionBody> OtherDeductions)
    : ICommand<Result<SettlementMutationResponse>>, IContractMutationCommand;
