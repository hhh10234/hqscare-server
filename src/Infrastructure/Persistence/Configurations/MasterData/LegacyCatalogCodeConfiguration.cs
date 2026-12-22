#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal static class LegacyCatalogCodeConfiguration
{
    internal const string OrchardCode = "OrchardCode";
    internal const string ZoneCode = "ZoneCode";
    internal const string RowCode = "RowCode";
    internal const string Code = "Code";

    internal static void Configure<TEntity>(EntityTypeBuilder<TEntity> builder, string propertyName)
        where TEntity : class
    {
        // Preserve an existing code even when EF attaches an entity for a detached update.
        builder.Property<string>(propertyName)
            .HasMaxLength(LegacyCatalogCode.MaxLength)
            .IsUnicode(false)
            .IsRequired()
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
    }
}
#endif
