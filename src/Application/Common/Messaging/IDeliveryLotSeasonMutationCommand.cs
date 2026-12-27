namespace HQSCare.Application.Common.Messaging;

// Mutation of an existing delivery lot that also takes the crop season row lock of the lot, after the contract lock
// (AMENDMENT-v0.6 §4: harvest usage must not change between the check and the commit).
public interface IDeliveryLotSeasonMutationCommand : IDeliveryLotMutationCommand;
