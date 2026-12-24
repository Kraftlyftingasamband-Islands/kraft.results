using KRAFT.Results.WebApi.Features.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Clubs.ClubAdmins;

internal sealed class ClubAdminConfiguration : IEntityTypeConfiguration<ClubAdmin>
{
    public void Configure(EntityTypeBuilder<ClubAdmin> builder)
    {
        builder.ToTable("ClubAdmins", "dbo");

        builder.HasKey(e => e.ClubAdminId);

        // A user administers at most one club at a time; ended records stay as history.
        builder.HasIndex(e => e.UserId, "IX_ClubAdmins_UserId_Active")
            .IsUnique()
            .HasFilter("[EndedOn] IS NULL");

        builder.HasIndex(e => e.ClubId, "IX_ClubAdmins_ClubId");

        builder.Property(e => e.Username)
            .HasMaxLength(ClubAdmin.UsernameMaxLength)
            .IsRequired();

        builder.Property(e => e.AppointedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.AppointedBy)
            .HasMaxLength(ClubAdmin.UsernameMaxLength)
            .IsRequired();

        builder.Property(e => e.EndedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.EndedBy)
            .HasMaxLength(ClubAdmin.UsernameMaxLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("FK_ClubAdmins_Users");

        builder.HasOne<Club>()
            .WithMany()
            .HasForeignKey(e => e.ClubId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ClubAdmins_Teams");
    }
}
