using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Athletes.ClubHistory;

internal sealed class ClubHistoryEntryConfiguration : IEntityTypeConfiguration<ClubHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ClubHistoryEntry> builder)
    {
        builder.ToTable("ClubHistory", "dbo");

        builder.HasKey(e => e.ClubHistoryEntryId);

        builder.HasIndex(e => new { e.AthleteId, e.StartDate }, "IX_ClubHistory_AthleteId_StartDate")
            .IsUnique();

        builder.HasIndex(e => e.ClubId, "IX_ClubHistory_ClubId");

        builder.Property(e => e.StartDate)
            .HasColumnType("date");

        builder.Property(e => e.IsEstimated)
            .HasDefaultValue(false);

        builder.Property(e => e.HasBoardExemption)
            .HasDefaultValue(false);

        builder.Property(e => e.CreatedBy)
            .HasMaxLength(ClubHistoryEntry.UsernameMaxLength);

        builder.Property(e => e.CreatedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.ChangedBy)
            .HasMaxLength(ClubHistoryEntry.UsernameMaxLength);

        builder.Property(e => e.ChangedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.EnteredByClubBy)
            .HasMaxLength(ClubHistoryEntry.UsernameMaxLength);

        builder.Property(e => e.EnteredByClubOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.EnteredByClubPreviousStartDate)
            .HasColumnType("date");

        builder.HasOne(e => e.Club)
            .WithMany()
            .HasForeignKey(e => e.ClubId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_ClubHistory_Teams");
    }
}
