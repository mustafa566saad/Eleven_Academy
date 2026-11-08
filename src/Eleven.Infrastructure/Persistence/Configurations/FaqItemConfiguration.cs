using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class FaqItemConfiguration : IEntityTypeConfiguration<FaqItem>
{
    public void Configure(EntityTypeBuilder<FaqItem> builder)
    {
        builder.ToTable("FaqItems");

        builder.HasKey(f => f.Id);

        builder.Property(f => f.DisplayOrder)
            .IsRequired();

        builder.Property(f => f.IsPublished)
            .IsRequired();

        builder.Property(f => f.CreatedAt)
            .IsRequired();

        builder.HasIndex(f => f.DisplayOrder);
        builder.HasIndex(f => f.IsPublished);

        builder.HasMany(f => f.Translations)
            .WithOne(tr => tr.FaqItem)
            .HasForeignKey(tr => tr.FaqItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
