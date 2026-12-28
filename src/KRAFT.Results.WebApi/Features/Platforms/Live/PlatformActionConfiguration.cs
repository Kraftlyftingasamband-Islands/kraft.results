using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal sealed class PlatformActionConfiguration : IEntityTypeConfiguration<PlatformAction>
{
    public void Configure(EntityTypeBuilder<PlatformAction> builder)
    {
        builder.ToTable("PlatformActions", "dbo");

        builder.HasKey(e => e.PlatformActionId);

        builder.HasIndex(e => new { e.PlatformId, e.CreatedAt }, "IX_PlatformActions_PlatformId_CreatedAt");

        builder.Property(e => e.Kind)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(e => e.Discipline).HasColumnName("DisciplineId");

        builder.Property(e => e.RulesBroken).HasMaxLength(200);

        builder.Property(e => e.CreatedBy).HasMaxLength(50);

        builder.Property(e => e.UndoneBy).HasMaxLength(50);

        builder.Ignore(e => e.IsUndone);

        // The record of a platform's actions goes with the platform.
        builder.HasOne<Platform>()
            .WithMany()
            .HasForeignKey(e => e.PlatformId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_PlatformActions_Platforms");
    }
}
