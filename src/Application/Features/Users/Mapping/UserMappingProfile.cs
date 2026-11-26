using AutoMapper;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Mapping;

public sealed class UserMappingProfile : Profile
{
    public UserMappingProfile()
    {
        CreateMap<User, UserDto>();
        CreateMap<User, UserProfileDto>()
            .ForCtorParam(nameof(UserProfileDto.MustChangePassword), opt => opt.MapFrom(_ => false))
            .ForCtorParam(nameof(UserProfileDto.OrchardId), opt => opt.MapFrom(_ => (Guid?)null))
            .ForCtorParam(nameof(UserProfileDto.OrchardName), opt => opt.MapFrom(_ => (string?)null))
            .ForCtorParam(nameof(UserProfileDto.OrchardAddress), opt => opt.MapFrom(_ => (string?)null))
            .ForCtorParam(nameof(UserProfileDto.EmailVerified), opt => opt.MapFrom(u => u.EmailVerifiedAt != null));
    }
}
