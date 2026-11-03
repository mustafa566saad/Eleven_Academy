using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Eleven.Infrastructure.Persistence;

public class ElevenDbContextFactory : IDesignTimeDbContextFactory<ElevenDbContext>
{
    public ElevenDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ElevenDbContext>();
        optionsBuilder.UseSqlServer("Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=true");
        return new ElevenDbContext(optionsBuilder.Options);
    }
}
