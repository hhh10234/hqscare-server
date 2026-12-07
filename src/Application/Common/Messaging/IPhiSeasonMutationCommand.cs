namespace HQSCare.Application.Common.Messaging;

public interface IPhiSeasonMutationCommand
{
    Guid CropSeasonId { get; }
}
