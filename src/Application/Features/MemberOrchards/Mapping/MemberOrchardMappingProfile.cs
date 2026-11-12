using AutoMapper;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards.Mapping;

public sealed class MemberOrchardMappingProfile : Profile
{
    public MemberOrchardMappingProfile()
    {
        CreateMap<MemberOrchard, MemberOrchardDetailDto>();
        CreateMap<MemberOrchard, MemberOrchardDto>()
            .ForCtorParam(nameof(MemberOrchardDto.Status), opt => opt.MapFrom(src => src.Status.ToString()));
    }
}
