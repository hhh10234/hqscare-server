using AutoMapper;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Mapping;

public sealed class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<User, UserResponse>();
    }
}
