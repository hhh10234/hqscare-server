using AutoMapper;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Notifications.Mapping;

public sealed class NotificationMappingProfile : Profile
{
    public NotificationMappingProfile()
    {
        CreateMap<Notification, NotificationResponse>();
    }
}
