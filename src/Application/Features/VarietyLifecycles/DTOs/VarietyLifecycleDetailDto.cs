namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record VarietyLifecycleDetailDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
    public IReadOnlyList<LifecycleStageDto> Stages { get; init; } = [];

    public VarietyLifecycleDetailDto()
    {
    }

    public VarietyLifecycleDetailDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
