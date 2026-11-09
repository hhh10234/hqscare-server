using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantInformationDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid PlantPositionId { get; init; }
    public Guid VarietyId { get; init; }
    public DateOnly PlantingDate { get; init; }
    public string? Notes { get; init; }
    public PlantLifecycleStatus LifecycleStatus { get; init; }
    public DateOnly StatusEffectiveDate { get; init; }
    public string? StatusReason { get; init; }
    public Guid? ReplacesPlantId { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public PlantInformationDto()
    {
    }

    public PlantInformationDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
