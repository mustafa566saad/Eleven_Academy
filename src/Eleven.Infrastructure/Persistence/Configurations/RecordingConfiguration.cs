using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class RecordingConfiguration : IEntityTypeConfiguration<Recording>
{
    public void Configure(EntityTypeBuilder<Recording> builder)
    {
        builder.ToTable("Recordings");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Url)
            .HasMaxLength(1000);

        builder.Property(r => r.StorageKey)
            .HasMaxLength(500);

        builder.Property(r => r.DurationSeconds);

        builder.Property(r => r.CreatedBy)
            .HasMaxLength(256);

        builder.Property(r => r.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(r => r.IsDeleted)
            .IsRequired();

        builder.HasIndex(r => r.SessionId);
        builder.HasIndex(r => r.IsDeleted);

        builder.HasOne(r => r.Session)
            .WithMany(s => s.Recordings)
            .HasForeignKey(r => r.SessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

