using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class TestimonialConfiguration : IEntityTypeConfiguration<Testimonial>
{
    public void Configure(EntityTypeBuilder<Testimonial> builder)
    {
        builder.ToTable("Testimonials");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.AuthorName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.PhotoStorageKey)
            .HasMaxLength(500);

        builder.Property(t => t.DisplayOrder)
            .IsRequired();

        builder.Property(t => t.IsPublished)
            .IsRequired();

        builder.Property(t => t.CreatedAt)
            .IsRequired();

        builder.HasIndex(t => t.DisplayOrder);
        builder.HasIndex(t => t.IsPublished);

        builder.HasMany(t => t.Translations)
            .WithOne(tr => tr.Testimonial)
            .HasForeignKey(tr => tr.TestimonialId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
