using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.ToTable("Announcements");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title)
            .HasMaxLength(AnnouncementRules.MaxTitleLength)
            .IsRequired();

        builder.Property(x => x.Body)
            .HasMaxLength(AnnouncementRules.MaxBodyLength)
            .IsRequired();

        builder.Property(x => x.AudienceType)
            .IsRequired();

        builder.Property(x => x.AudienceRoleName)
            .HasMaxLength(AnnouncementRules.MaxRoleNameLength);

        builder.Property(x => x.IsPublished)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.CreatedBy)
            .HasMaxLength(256);

        builder.Property(x => x.UpdatedBy)
            .HasMaxLength(256);

        builder.HasIndex(x => new { x.IsPublished, x.PublishedAt });
        builder.HasIndex(x => new { x.AudienceType, x.AudienceCohortId });
        builder.HasIndex(x => x.AudienceCohortId);
        builder.HasIndex(x => x.IsDeleted);

        builder.HasOne(x => x.AudienceCohort)
            .WithMany()
            .HasForeignKey(x => x.AudienceCohortId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
