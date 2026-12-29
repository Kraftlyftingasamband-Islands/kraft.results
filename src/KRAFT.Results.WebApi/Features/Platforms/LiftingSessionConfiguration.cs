using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal sealed class LiftingSessionConfiguration : IEntityTypeConfiguration<LiftingSession>
{
    public void Configure(EntityTypeBuilder<LiftingSession> builder)
    {
        builder.ToTable("LiftingSessions", "dbo");

        builder.HasKey(e => e.LiftingSessionId);

        builder.HasIndex(e => e.MeetId, "IX_LiftingSessions_MeetId");

        builder.Property(e => e.WeighInFrom).HasPrecision(0);

        builder.Ignore(e => e.TypedWeighInFrom);

        // Deleting a meet deletes its groups and sessions explicitly (DeleteMeetHandler).
        builder.HasOne<Meet>()
            .WithMany()
            .HasForeignKey(e => e.MeetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_LiftingSessions_Meets");
    }
}
