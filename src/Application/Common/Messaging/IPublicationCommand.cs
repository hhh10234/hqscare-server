namespace HQSCare.Application.Common.Messaging;

public interface IPublicationCommand
{
    Guid CropSeasonId { get; }
}
