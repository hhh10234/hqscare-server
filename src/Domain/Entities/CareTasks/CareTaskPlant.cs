using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskPlant : BaseEntity
{
    private CareTaskPlant()
    {
    }

    private CareTaskPlant(Guid id, Guid careTaskId, Guid plantId, DateTimeOffset? treatedAt = null)
        : base(id)
    {
        CareTaskId = careTaskId;
        PlantId = plantId;
        TreatedAt = treatedAt;
    }

    public Guid CareTaskId { get; private set; }

    public Guid PlantId { get; private set; }

    public DateTimeOffset? TreatedAt { get; private set; }

    public CareTask? CareTask { get; private set; }

    public Plant? Plant { get; private set; }

    internal static CareTaskPlant Create(Guid careTaskId, Guid plantId, DateTimeOffset? treatedAt = null)
    {
        return new CareTaskPlant(Guid.NewGuid(), careTaskId, plantId, treatedAt);
    }

    internal void MarkTreated(DateTimeOffset treatedAt)
    {
        TreatedAt = treatedAt;
    }
}
