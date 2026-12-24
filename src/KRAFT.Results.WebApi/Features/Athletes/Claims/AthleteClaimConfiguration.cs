using KRAFT.Results.WebApi.Features.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Athletes.Claims;

internal sealed class AthleteClaimConfiguration : IEntityTypeConfiguration<AthleteClaim>
{
    public void Configure(EntityTypeBuilder<AthleteClaim> builder)
    {
        builder.ToTable("AthleteClaims", "dbo");

        builder.HasKey(e => e.AthleteClaimId);

        // A user has at most one waiting or approved claim; ended claims stay as history.
        builder.HasIndex(e => e.UserId, "IX_AthleteClaims_UserId_Active")
            .IsUnique()
            .HasFilter("[Status] IN ('Waiting', 'Approved')");

        // An athlete belongs to at most one user.
        builder.HasIndex(e => e.AthleteId, "IX_AthleteClaims_AthleteId_Approved")
            .IsUnique()
            .HasFilter("[Status] = 'Approved'");

        builder.HasIndex(e => new { e.AthleteId, e.Status }, "IX_AthleteClaims_AthleteId_Status");

        builder.Property(e => e.Status)
            .HasConversion<string>()
            .HasMaxLength(AthleteClaim.StatusMaxLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(e => e.Username)
            .HasMaxLength(AthleteClaim.UsernameMaxLength)
            .IsRequired();

        builder.Property(e => e.RequestedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.RequestedBy)
            .HasMaxLength(AthleteClaim.UsernameMaxLength)
            .IsRequired();

        builder.Property(e => e.AnsweredOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.AnsweredBy)
            .HasMaxLength(AthleteClaim.UsernameMaxLength);

        builder.Property(e => e.WithdrawnOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.WithdrawnBy)
            .HasMaxLength(AthleteClaim.UsernameMaxLength);

        builder.Property(e => e.UndoneOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.UndoneBy)
            .HasMaxLength(AthleteClaim.UsernameMaxLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("FK_AthleteClaims_Users");

        // Deleting an athlete removes its ended claims explicitly and is refused while one is active.
        builder.HasOne<Athlete>()
            .WithMany()
            .HasForeignKey(e => e.AthleteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_AthleteClaims_Athletes");
    }
}
