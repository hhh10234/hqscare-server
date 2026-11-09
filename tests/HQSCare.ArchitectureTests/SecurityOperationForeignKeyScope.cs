using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore.Metadata;

namespace HQSCare.ArchitectureTests;

internal static class SecurityOperationForeignKeyScope
{
    // Historical batch totals predate ADR-023; exclude only its reviewed relationship identities.
    public static bool IsG6Relationship(IForeignKey foreignKey)
    {
        if (foreignKey.Properties.Count != 1)
        {
            return false;
        }

        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var principal = foreignKey.PrincipalEntityType.ClrType;
        var property = foreignKey.Properties[0].Name;
        return (dependent == typeof(SecurityOperation) && principal == typeof(User)
                && (property == nameof(SecurityOperation.ActorId) || property == nameof(SecurityOperation.TargetUserId)))
            || (dependent == typeof(SecurityOperationEvent) && principal == typeof(SecurityOperation)
                && property == nameof(SecurityOperationEvent.OperationId))
            || (dependent == typeof(ChangeHistory) && principal == typeof(SecurityOperation)
                && property == nameof(ChangeHistory.SecurityOperationId));
    }
}
