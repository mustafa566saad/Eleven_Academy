using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Eleven.Infrastructure.Persistence;

public class ElevenDbContextFactory : IDesignTimeDbContextFactory<ElevenDbContext>
{
    public ElevenDbContext CreateDbContext(string[] args)
    {
        var basePath = Directory.GetCurrentDirectory();
        var apiPath = Path.Combine(basePath, "src", "Eleven.Api");
        if (!Directory.Exists(apiPath))
        {
            apiPath = Path.Combine(basePath, "..", "Eleven.Api");
        }
        if (!Directory.Exists(apiPath))
        {
            apiPath = basePath;
        }

        var config = new ConfigurationBuilder()
            .SetBasePath(apiPath)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = config.GetConnectionString("Default")
            ?? "Server=.;Database=ElevenAcademy;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

        var optionsBuilder = new DbContextOptionsBuilder<ElevenDbContext>();
        optionsBuilder.UseSqlServer(connectionString);
        return new ElevenDbContext(optionsBuilder.Options);
    }
}


