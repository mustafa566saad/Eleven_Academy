using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Persistence;

public class ElevenDbContext : DbContext
{
    public ElevenDbContext(DbContextOptions<ElevenDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ElevenDbContext).Assembly);
    }
}
