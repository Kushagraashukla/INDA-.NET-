using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Identity;

/// <summary>T17 <c>idn_user</c> (DATABASE_DESIGN §4.4).</summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("idn_user");
        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.Username).HasTextColumn("username")
            .UseCollation(SchemaConventions.CaseInsensitiveCollation);
        builder.Property(e => e.DisplayName).HasTextColumn("display_name");
        builder.Property(e => e.PasswordHash).HasTextColumn("password_hash");
        builder.Property(e => e.PersonId).HasTextColumn("person_id");
        builder.Property(e => e.StatusCode).HasTextColumn("status_code")
            .HasDefaultValue(UserStatuses.Active).ValueGeneratedNever();
        builder.HasCodeCheck("status_code", UserStatuses.All);
        builder.HasBooleanColumn(e => e.MustChangePassword, "must_change_password", defaultValue: true);
        builder.Property(e => e.FailedLoginCount).HasIntegerColumn("failed_login_count")
            .HasDefaultValue(0).ValueGeneratedNever();
        builder.HasCheck("failed_login_count", "failed_login_count >= 0");
        builder.Property(e => e.LockoutUntilAt).HasUtcTimestampColumn("lockout_until_at");
        builder.Property(e => e.LastLoginAt).HasUtcTimestampColumn("last_login_at");
        builder.Property(e => e.PasswordChangedAt).HasUtcTimestampColumn("password_changed_at");
        builder.HasBooleanColumn(e => e.IsSystem, "is_system", defaultValue: false);
        builder.HasCheck("password_hash", "is_system = 1 OR password_hash IS NOT NULL");
        builder.Property(e => e.CreatedAt).HasUtcTimestampColumn("created_at");
        builder.HasRowVersion(e => e.RowVersion);

        builder.HasRestrictedReference<User, Person>(e => e.PersonId, "person_id");

        builder.HasIndex(e => e.Username).IsUnique().HasDatabaseName("ux_idn_user_username");
        builder.HasIndex(e => e.PersonId).IsUnique().HasFilter("person_id IS NOT NULL")
            .HasDatabaseName("ux_idn_user_person_id");
        builder.HasIndex(e => e.IsSystem).IsUnique().HasFilter("is_system = 1")
            .HasDatabaseName("ux_idn_user_is_system");
    }
}
