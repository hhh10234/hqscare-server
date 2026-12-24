namespace HQSCare.Application.Common.Messaging;

// AMENDMENT-v0.8 B2-B4: commands on an allocation, supplementary request or commitment adjustment lock that record's contract.
public interface IOfferMutationCommand : IContractMutationCommand
{
    OfferTarget Target { get; }
    Guid TargetId { get; }
}

public enum OfferTarget
{
    Allocation = 1,
    Supplementary = 2,
    Adjustment = 3
}
