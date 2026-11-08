using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class SiteSettingConfiguration : IEntityTypeConfiguration<SiteSetting>
{
    public void Configure(EntityTypeBuilder<SiteSetting> builder)
    {
        builder.ToTable("SiteSettings");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Key)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(s => s.Key)
            .IsUnique();

        builder.Property(s => s.ValueType)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(s => s.Value)
            .HasMaxLength(4000);

        builder.Property(s => s.Description)
            .HasMaxLength(500);

        builder.Property(s => s.IsPublic)
            .IsRequired();

        builder.HasMany(s => s.Translations)
            .WithOne(t => t.SiteSetting)
            .HasForeignKey(t => t.SiteSettingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

