using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRAFT.Results.WebApi.Features.Participations;

internal sealed class RequestedWeightConfiguration : IEntityTypeConfiguration<RequestedWeight>
{
    public void Configure(EntityTypeBuilder<RequestedWeight> builder)
    {
        builder.ToTable("RequestedWeights", "dbo");

        builder.HasKey(e => e.RequestedWeightId);

        builder.HasIndex(e => new { e.ParticipationId, e.Discipline, e.Round }, "IX_RequestedWeights_ParticipationId_DisciplineId_Round")
            .IsUnique();

        builder.Property(e => e.Discipline).HasColumnName("DisciplineId");

        builder.Property(e => e.Weight)
            .HasColumnType("decimal(18, 2)");

        builder.Property(e => e.CreatedBy)
            .HasMaxLength(50);

        builder.Property(e => e.CreatedOn)
            .HasColumnType("datetime");

        builder.Property(e => e.ModifiedBy)
            .HasMaxLength(50);

        builder.Property(e => e.ModifiedOn)
            .HasColumnType("datetime");

        // Removing a participation removes what the lifter asked for with it.
        builder.HasOne<Participation>()
            .WithMany(p => p.RequestedWeights)
            .HasForeignKey(e => e.ParticipationId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_RequestedWeights_Participations");
    }
}
