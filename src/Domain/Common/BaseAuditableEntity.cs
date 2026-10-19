namespace HQSCare.Domain.Common;

public abstract class BaseAuditableEntity<TId> : BaseEntity<TId>, IAuditableEntity
    where TId : notnull
{
    protected BaseAuditableEntity()
    {
    }

    protected BaseAuditableEntity(TId id) : base(id)
    {
    }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }

    public Guid? ModifiedBy { get; set; }
}

public abstract class BaseAuditableEntity : BaseAuditableEntity<Guid>
{
    protected BaseAuditableEntity()
    {
    }

    protected BaseAuditableEntity(Guid id) : base(id)
    {
    }
}
