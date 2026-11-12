using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed class CreateCareTaskResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public CareTaskStatus Status { get; init; }
    public IReadOnlyList<TaskResourceShortageWarningDto> ShortageWarnings { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CreateCareTaskResponseDto()
    {
    }

    public CreateCareTaskResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
