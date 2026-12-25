namespace HQSCare.Application.Common.Messaging;

// AMENDMENT-v0.8 B2-B4, v0.9 §5: commands on an allocation, supplementary request, commitment adjustment or an orchard's
// answer to a settlement statement lock that record's contract.
public interface IOfferMutationCommand : IContractMutationCommand
{
    OfferTarget Target { get; }
    Guid TargetId { get; }
}

public enum OfferTarget
{
    Allocation = 1,
    Supplementary = 2,
    Adjustment = 3,
    SettlementStatement = 4
}
