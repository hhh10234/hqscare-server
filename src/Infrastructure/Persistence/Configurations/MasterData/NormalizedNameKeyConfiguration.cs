using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal static class NormalizedNameKeyConfiguration
{
#if NAME_KEY_DROP
    internal static void Configure<TEntity>(EntityTypeBuilder<TEntity> builder, string indexName, string? scope = null)
#else
    internal static void Configure<TEntity>(EntityTypeBuilder<TEntity> builder)
#endif
        where TEntity : class
    {
        const string key = "NormalizedNameKey";
        var property = builder.Property<byte[]>(key).HasColumnType("varbinary(1683)");
#if NAME_KEY_DROP
        property.IsRequired();
        builder.HasIndex(scope is null ? [key] : [scope, key]).IsUnique().HasDatabaseName(indexName);
#else
        // The historical Expand model must remain compatible with writers that omit the key.
        property.IsRequired(false);
#endif
    }
}
