using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests.DTOs;

public sealed record SupplyRequestMutationDto
{
    private readonly Func<byte[]> _rowVersion;
    public Guid Id { get; }
    public Guid OutputContractId { get; }
    public string RequestCode { get; }
    public SupplyRequestStatus Status { get; }
    public DateOnly? PublishedDate { get; }
    public string? Notes { get; }
    public byte[] RowVersion => _rowVersion();
    public IReadOnlyList<SupplyRequestItemDto> Items { get; }

    // AMENDMENT-v0.8 B1: set once the cooperative closed registration.
    public DateTimeOffset? RegistrationClosedAt { get; init; }

    public SupplyRequestMutationDto(Guid id, Guid outputContractId, string requestCode, SupplyRequestStatus status,
        DateOnly? publishedDate, string? notes, IReadOnlyList<SupplyRequestItemDto> items, Func<byte[]> rowVersion)
    {
        Id = id;
        OutputContractId = outputContractId;
        RequestCode = requestCode;
        Status = status;
        PublishedDate = publishedDate;
        Notes = notes;
        Items = items;
        _rowVersion = rowVersion;
    }
}
