using AutoMapper;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Mapping;

public sealed class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<User, UserDto>();
        CreateMap<User, UserProfileDto>();
    }
}
