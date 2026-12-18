using System.Runtime.CompilerServices;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class NormalizedNameKeyWriter
{
    private readonly ConditionalWeakTable<object, string> _storedNames = new();

    public void OnTracked(object? sender, EntityTrackedEventArgs args)
    {
        var entry = args.Entry;
        // Attach/Update can fabricate an EF original-value snapshot. Only a tracking query or
        // a successful save in this context establishes the stored name.
        if (args.FromQuery && GetNameProperty(entry) is { } name)
        {
            _storedNames.AddOrUpdate(entry.Entity, (string)name.CurrentValue!);
        }
        else
        {
            _storedNames.Remove(entry.Entity);
        }
    }

    public List<(object Entity, string Name)>? Prepare(ApplicationDbContext context)
    {
        List<(object Entity, string Name)>? writes = null;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified) || GetNameProperty(entry) is not { } name)
            {
                continue;
            }

            var key = entry.Property("NormalizedNameKey");
            var currentName = (string)name.CurrentValue!;
            if (entry.State == EntityState.Modified)
            {
                if (!name.IsModified)
                {
                    key.IsModified = false;
                    continue;
                }

                if (!_storedNames.TryGetValue(entry.Entity, out var storedName)
                    || !string.Equals(storedName, (string?)name.OriginalValue, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Load the stored name in this context before updating it.");
                }

                if (string.Equals(storedName, currentName, StringComparison.Ordinal))
                {
                    // A non-rename must also leave any pre-Bridge missing or stale key alone.
                    key.IsModified = false;
                    continue;
                }
            }

            var encoded = NormalizedNameKey.Encode(currentName);
            if (encoded.Length == 1)
            {
                throw new InvalidOperationException("A stored name must have a nonempty normalized key.");
            }

            key.CurrentValue = encoded;
            if (entry.State == EntityState.Modified)
            {
                key.IsModified = true;
            }

            (writes ??= []).Add((entry.Entity, currentName));
        }

        return writes;
    }

    public void RecordSavedNames(List<(object Entity, string Name)>? writes)
    {
        if (writes is null)
        {
            return;
        }

        foreach (var (entity, name) in writes)
        {
            _storedNames.AddOrUpdate(entity, name);
        }
    }

    private static PropertyEntry? GetNameProperty(EntityEntry entry)
    {
        var property = entry.Entity switch
        {
            MemberOrchard => nameof(MemberOrchard.OrchardName),
            Zone => nameof(Zone.ZoneName),
            PlantingRow => nameof(PlantingRow.RowName),
            FruitType => nameof(FruitType.Name),
            Variety => nameof(Variety.Name),
            _ => null,
        };
        return property is null ? null : entry.Property(property);
    }
}
