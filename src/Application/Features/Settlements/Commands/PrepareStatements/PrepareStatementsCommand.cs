using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Commands.PrepareStatements;

// UC-097 step 2: calculates or recalculates a draft for every orchard that still has something to settle.
public sealed record PrepareStatementsCommand(Guid OutputContractId) : ICommand<Result>, IContractMutationCommand;
