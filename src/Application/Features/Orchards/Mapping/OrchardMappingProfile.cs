using AutoMapper;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards.Mapping;

public sealed class OrchardMappingProfile : Profile
{
    public OrchardMappingProfile()
    {
        CreateMap<OrchardLayoutVersion, OrchardLayoutVersionSummaryResponse>()
            .ForCtorParam(nameof(OrchardLayoutVersionSummaryResponse.OrchardId), opt => opt.MapFrom(v => v.MemberOrchardId));
    }
}
