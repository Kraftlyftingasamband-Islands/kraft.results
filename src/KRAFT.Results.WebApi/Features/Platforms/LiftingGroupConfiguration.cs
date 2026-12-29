using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal sealed class LiftingGroupConfiguration : IEntityTypeConfiguration<LiftingGroup>
{
    public void Configure(EntityTypeBuilder<LiftingGroup> builder)
    {
        builder.ToTable("LiftingGroups", "dbo");

        builder.HasKey(e => e.LiftingGroupId);

        builder.HasIndex(e => e.MeetId, "IX_LiftingGroups_MeetId");

        builder.HasOne<Meet>()
            .WithMany()
            .HasForeignKey(e => e.MeetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_LiftingGroups_Meets");

        builder.HasOne<Platform>()
            .WithMany()
            .HasForeignKey(e => e.PlatformId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_LiftingGroups_Platforms");

        builder.HasOne(e => e.Session)
            .WithMany()
            .HasForeignKey(e => e.LiftingSessionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_LiftingGroups_LiftingSessions");
    }
}
