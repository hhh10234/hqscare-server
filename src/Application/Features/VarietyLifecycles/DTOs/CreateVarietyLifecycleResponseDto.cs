using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record CreateVarietyLifecycleResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CreateVarietyLifecycleResponseDto()
    {
    }

    public CreateVarietyLifecycleResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
