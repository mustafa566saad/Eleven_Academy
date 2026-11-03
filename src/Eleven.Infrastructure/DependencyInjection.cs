using Eleven.Application.Common.Interfaces;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Eleven.Infrastructure.Services;
using Eleven.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? "Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=true";

        services.AddDbContext<ElevenDbContext>(options =>
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ElevenDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(maxRetryCount: 3);
            }));

        services.AddDataProtection();

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.User.RequireUniqueEmail = true;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
        })
        .AddRoles<ApplicationRole>()
        .AddEntityFrameworkStores<ElevenDbContext>()
        .AddDefaultTokenProviders();

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddScoped<IPaymentGateway, CashPaymentGateway>();
        services.AddScoped<ILiveSessionProvider, NoOpLiveSessionProvider>();
        services.AddScoped<IEmailService, LoggingEmailService>();
        services.AddScoped<INotificationSender, LoggingNotificationSender>();

        return services;
    }
}
