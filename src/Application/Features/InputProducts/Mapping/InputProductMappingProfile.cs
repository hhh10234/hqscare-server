using AutoMapper;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputProducts.Mapping;

public sealed class InputProductMappingProfile : Profile
{
    public InputProductMappingProfile()
    {
        CreateMap<InputProduct, InputProductResponse>();
    }
}
