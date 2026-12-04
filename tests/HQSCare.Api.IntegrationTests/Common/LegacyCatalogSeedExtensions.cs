#if NAME_KEY_DROP || NAME_KEY_ENFORCE
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
#endif
using Microsoft.EntityFrameworkCore.ChangeTracking;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
using NUnit.Framework;
#endif

namespace HQSCare.Api.IntegrationTests.Common;

internal static class LegacyCatalogSeedExtensions
{
    private static bool HasLegacyCatalogCodes =>
#if NAME_KEY_DROP
        false;
#else
        true;
#endif

    // ApplicationDbContext writes the V1 key from the seeded display name in both profiles.
    public static void SetLegacyCatalogCode(this EntityEntry entry, string propertyName, string? value)
    {
        if (HasLegacyCatalogCodes)
        {
            entry.Property(propertyName).CurrentValue = value;
        }
    }

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    public static void AssertV1NameKey(this EntityEntry entry, string expectedName)
    {
        Assert.That(entry.Property("NormalizedNameKey").CurrentValue, Is.EqualTo(NormalizedNameKey.Encode(expectedName)));
    }

    public static async Task<string> FindDisplayNameTieAsync(ApplicationDbContext db, MemberOrchard first, CancellationToken ct)
    {
        var name = first.OrchardName;
        var key = NormalizedNameKey.Encode(name);
        // Exercise a real SQL display-name tie with two independently valid V1 keys.
        string[] candidates = [name.Insert(1, "\u200B"), name.Insert(1, "\u00AD"), "\uFF21" + name[1..]];
        foreach (var candidate in candidates)
        {
            if (!key.AsSpan().SequenceEqual(NormalizedNameKey.Encode(candidate)) &&
                await db.MemberOrchards.AnyAsync(orchard => orchard.Id == first.Id && orchard.OrchardName == candidate, ct))
            {
                return candidate;
            }
        }

        throw new AssertionException("The SQL display-name collation did not equate any of the distinct V1 keys.");
    }
#endif
}
