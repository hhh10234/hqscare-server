using AutoMapper;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.InputProducts;

public sealed class InputProductMappingProfile : Profile
{
    public InputProductMappingProfile()
    {
        CreateMap<InputProduct, InputProductDto>();
    }
}
