using KRAFT.Results.WebApi.Features.AgeCategories;
using KRAFT.Results.WebApi.Features.Athletes;
using KRAFT.Results.WebApi.Features.Meets;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Features.WeightCategories;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Nominations;

internal sealed class NominationConfiguration : IEntityTypeConfiguration<Nomination>
{
    public void Configure(EntityTypeBuilder<Nomination> builder)
    {
        builder.ToTable("Nominations", "dbo");

        builder.HasKey(e => e.NominationId);

        // One active registration or unanswered request per athlete and meet; withdrawn ones stay as history.
        builder.HasIndex(e => new { e.MeetId, e.AthleteId }, "IX_Nominations_MeetId_AthleteId_Active")
            .IsUnique()
            .HasFilter("[WithdrawnOn] IS NULL");

        builder.HasIndex(e => e.AthleteId, "IX_Nominations_AthleteId");

        // A participation weighs in one registration; the index also refuses the second of two simultaneous weigh-ins.
        builder.HasIndex(e => e.ParticipationId, "IX_Nominations_ParticipationId")
            .IsUnique()
            .HasFilter("[ParticipationId] IS NOT NULL");

        // A lot number is unique among a meet's registrations; a withdrawn one frees its number (DOMAIN.md § Lot number).
        builder.HasIndex(e => new { e.MeetId, e.LotNo }, "IX_Nominations_MeetId_LotNo_Active")
            .IsUnique()
            .HasFilter("[LotNo] IS NOT NULL AND [WithdrawnOn] IS NULL");

        builder.HasIndex(e => e.LiftingGroupId, "IX_Nominations_LiftingGroupId");

        builder.Property(e => e.RegisteredOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.RegisteredBy)
            .HasMaxLength(Nomination.UsernameMaxLength)
            .IsRequired();

        builder.Property(e => e.WithdrawnOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.WithdrawnBy)
            .HasMaxLength(Nomination.UsernameMaxLength);

        builder.Property(e => e.ChangedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.ChangedBy)
            .HasMaxLength(Nomination.UsernameMaxLength);

        builder.Property(e => e.RemovalReason)
            .HasMaxLength(Nomination.RemovalReasonMaxLength);

        builder.Property(e => e.RequestedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.RequestedBy)
            .HasMaxLength(Nomination.UsernameMaxLength);

        builder.Property(e => e.ApprovedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.ApprovedBy)
            .HasMaxLength(Nomination.UsernameMaxLength);

        builder.Property(e => e.DeclinedOn)
            .HasColumnType("datetime2");

        builder.Property(e => e.DeclinedBy)
            .HasMaxLength(Nomination.UsernameMaxLength);

        builder.Property(e => e.DeclineReason)
            .HasMaxLength(Nomination.DeclineReasonMaxLength);

        builder.Property(e => e.SquatNote)
            .HasMaxLength(RackNote.MaxLength);

        builder.Property(e => e.BenchNote)
            .HasMaxLength(RackNote.MaxLength);

        // Deleting a meet or an athlete is refused while a registration is active and removes withdrawn ones explicitly.
        builder.HasOne<Meet>()
            .WithMany()
            .HasForeignKey(e => e.MeetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Nominations_Meets");

        builder.HasOne<Athlete>()
            .WithMany()
            .HasForeignKey(e => e.AthleteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Nominations_Athletes");

        builder.HasOne<Participation>()
            .WithMany()
            .HasForeignKey(e => e.ParticipationId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("FK_Nominations_Participations");

        // Removing a group clears its lifters first; a group never takes lifters with it.
        builder.HasOne<LiftingGroup>()
            .WithMany()
            .HasForeignKey(e => e.LiftingGroupId)
            .OnDelete(DeleteBehavior.ClientSetNull)
            .HasConstraintName("FK_Nominations_LiftingGroups");

        builder.HasOne<AgeCategory>()
            .WithMany()
            .HasForeignKey(e => e.AgeCategoryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Nominations_AgeCategories");

        builder.HasOne<WeightCategory>()
            .WithMany()
            .HasForeignKey(e => e.WeightCategoryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Nominations_WeightCategories");
    }
}
