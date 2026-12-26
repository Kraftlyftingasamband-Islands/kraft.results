using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Users;

internal sealed class PasswordResetLinkConfiguration : IEntityTypeConfiguration<PasswordResetLink>
{
    public void Configure(EntityTypeBuilder<PasswordResetLink> builder)
    {
        builder.ToTable("PasswordResetLinks", "dbo");

        builder.HasKey(e => e.PasswordResetLinkId);

        builder.HasIndex(e => e.TokenHash, "IX_PasswordResetLinks_TokenHash").IsUnique();

        builder.HasIndex(e => e.UserId, "IX_PasswordResetLinks_UserId");

        builder.Property(e => e.TokenHash)
            .HasColumnType($"binary({PasswordResetLink.TokenHashLength})")
            .IsRequired();

        builder.Property(e => e.CreatedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.ExpiresOn)
            .HasColumnType("datetime2");

        // Two requests using one link at once: the second update finds UsedOn already set and fails.
        builder.Property(e => e.UsedOn)
            .HasColumnType("datetime2")
            .IsConcurrencyToken();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_PasswordResetLinks_Users");
    }
}
