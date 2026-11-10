using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class CourseTranslationConfiguration : IEntityTypeConfiguration<CourseTranslation>
{
    public void Configure(EntityTypeBuilder<CourseTranslation> builder)
    {
        builder.ToTable("CourseTranslations");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(t => t.Title)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.Description)
            .HasMaxLength(4000)
            .IsRequired();

        builder.Property(t => t.ShortDescription)
            .HasMaxLength(500);

        builder.Property(t => t.WhatYouLearn)
            .HasMaxLength(4000);

        builder.HasIndex(t => t.CourseId);

        builder.HasIndex(t => new { t.CourseId, t.LanguageCode })
            .IsUnique();

        builder.HasOne(t => t.Course)
            .WithMany(c => c.Translations)
            .HasForeignKey(t => t.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

