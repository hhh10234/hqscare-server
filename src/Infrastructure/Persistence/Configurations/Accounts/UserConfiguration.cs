using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Username)
            .HasMaxLength(User.MaxUsernameLength)
            .IsUnicode(false)
            .IsRequired();

        builder.HasIndex(u => u.Username)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.Property(u => u.Email)
            .HasMaxLength(User.MaxEmailLength)
            .IsRequired();

        builder.HasIndex(u => u.Email)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.Property(u => u.PasswordHash)
            .IsRequired();

        builder.Property(u => u.FullName)
            .HasMaxLength(User.MaxFullNameLength)
            .IsRequired();

        builder.Property(u => u.PhoneNumber)
            .HasMaxLength(User.MaxPhoneNumberLength);

        builder.Property(u => u.Role)
            .HasMaxLength(User.MaxRoleLength)
            .IsRequired();

        builder.Property(u => u.HasTemporaryPassword).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.TemporaryPasswordConsumed).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.LastAuthenticatedSessionId);

        builder.Property(u => u.MustChangePassword)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(u => u.IsActive)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(u => u.IsDeleted)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(u => u.DeletedAt);

        builder.Property(u => u.DeletedBy);

        builder.Property(u => u.RowVersion)
            .IsRowVersion();

        builder.HasQueryFilter(u => !u.IsDeleted);

        builder.HasMany(u => u.RefreshTokens)
            .WithOne()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(u => u.RefreshTokens)
            .AutoInclude(false);
    }
}
