using KRAFT.Results.WebApi.Features.Meets;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Platforms;

internal sealed class PlatformConfiguration : IEntityTypeConfiguration<Platform>
{
    public void Configure(EntityTypeBuilder<Platform> builder)
    {
        builder.ToTable("Platforms", "dbo");

        builder.HasKey(e => e.PlatformId);

        builder.HasIndex(e => e.MeetId, "IX_Platforms_MeetId");

        builder.Property(e => e.RowVersion).IsRowVersion();

        builder.Property(e => e.DisplayKey)
            .HasConversion(key => key.Value, value => PlatformDisplayKey.FromStored(value))
            .HasMaxLength(PlatformDisplayKey.Length)
            .IsUnicode(false)
            .IsRequired();

        builder.HasIndex(e => e.DisplayKey, "IX_Platforms_DisplayKey").IsUnique();

        builder.Ignore(e => e.Locked);

        builder.Ignore(e => e.Clock);

        // Deleting a meet deletes its groups and platforms explicitly (DeleteMeetHandler).
        builder.HasOne<Meet>()
            .WithMany()
            .HasForeignKey(e => e.MeetId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Platforms_Meets");
    }
}
