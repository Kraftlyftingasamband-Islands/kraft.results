using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Users;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", "dbo");

        builder.HasIndex(e => e.Username, UserIndexes.UsernameUnique).IsUnique();

        builder.HasIndex(e => e.Email, UserIndexes.EmailUnique)
            .IsUnique()
            .HasFilter("[Email] IS NOT NULL");

        // Existing users get the time the column was added, so answers from before then raise no notice.
        builder.Property(e => e.AnswersSeenOn)
            .HasColumnType("datetime2")
            .HasDefaultValueSql("(sysutcdatetime())", "DF_Users_AnswersSeenOn");

        builder.Property(e => e.CreatedBy)
            .HasMaxLength(50)
            .HasDefaultValue("klaus", "DF_Users_CreatedBy");

        builder.Property(e => e.CreatedOn)
            .HasDefaultValueSql("(getdate())", "DF_Users_Created")
            .HasColumnType("datetime");

        builder.Property(e => e.Email)
            .HasMaxLength(100);

        builder.Property(e => e.Firstname)
            .HasMaxLength(50);

        builder.Property(e => e.Lastname)
            .HasMaxLength(50);

        // Existing and admin-created accounts were not self-registered.
        builder.Property(e => e.IsSelfRegistered)
            .HasDefaultValue(false, "DF_Users_IsSelfRegistered");

        builder.Property(e => e.ModifiedBy)
            .HasMaxLength(50)
            .HasDefaultValue("klaus", "DF_Users_ModifiedBy");

        builder.Property(e => e.ModifiedOn)
            .HasDefaultValueSql("(getdate())", "DF_Users_Modified")
            .HasColumnType("datetime");

        builder.Property(e => e.PasswordChangedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.Password)
            .HasMaxLength(256)
            .HasConversion(
                x => x.Value,
                x => ValueObjects.Password.Parse(x));

        builder.Property(e => e.Username)
            .HasMaxLength(50);
    }
}
