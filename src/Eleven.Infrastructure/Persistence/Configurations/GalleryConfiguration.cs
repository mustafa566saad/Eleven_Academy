using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class GalleryConfiguration : IEntityTypeConfiguration<Gallery>
{
    public void Configure(EntityTypeBuilder<Gallery> builder)
    {
        builder.ToTable("Galleries");

        builder.HasKey(g => g.Id);

        builder.Property(g => g.FileKey)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(g => g.DisplayOrder)
            .IsRequired();

        builder.Property(g => g.CreatedAt)
            .IsRequired();

        builder.HasIndex(g => g.DisplayOrder);
    }
}
