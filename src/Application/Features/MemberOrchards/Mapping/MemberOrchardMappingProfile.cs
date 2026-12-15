using AutoMapper;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards.Mapping;

public sealed class MemberOrchardMappingProfile : Profile
{
    public MemberOrchardMappingProfile()
    {
        CreateMap<MemberOrchard, MemberOrchardDetailResponse>();
        CreateMap<MemberOrchard, MemberOrchardResponse>()
            .ForCtorParam(nameof(MemberOrchardResponse.Status), opt => opt.MapFrom(o => o.Status.ToString()));
    }
}
