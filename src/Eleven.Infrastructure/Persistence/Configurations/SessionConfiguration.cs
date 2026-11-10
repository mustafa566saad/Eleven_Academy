using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("Sessions");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Title)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(s => s.Description)
            .HasMaxLength(2000);

        builder.Property(s => s.Type)
            .IsRequired();

        builder.Property(s => s.StartsAt)
            .IsRequired();

        builder.Property(s => s.EndsAt)
            .IsRequired();

        builder.Property(s => s.MeetingLink)
            .HasMaxLength(500);

        builder.Property(s => s.Room)
            .HasMaxLength(100);

        builder.Property(s => s.DisplayOrder)
            .IsRequired();

        builder.Property(s => s.CreatedBy)
            .HasMaxLength(256);

        builder.Property(s => s.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(s => s.IsDeleted)
            .IsRequired();

        builder.HasIndex(s => s.CohortId);
        builder.HasIndex(s => new { s.CohortId, s.DisplayOrder });
        builder.HasIndex(s => s.IsDeleted);

        builder.HasOne(s => s.Cohort)
            .WithMany(c => c.Sessions)
            .HasForeignKey(s => s.CohortId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Recordings)
            .WithOne(r => r.Session)
            .HasForeignKey(r => r.SessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

