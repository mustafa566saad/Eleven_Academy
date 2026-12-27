using System.Security.Claims;
using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Infrastructure.Catalog;
using Eleven.Infrastructure.Common;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Notifications;
using Eleven.Infrastructure.Persistence;
using Eleven.Infrastructure.Persistence.Interceptors;
using Eleven.Infrastructure.Services;
using Eleven.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Eleven.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? "Server=.;Database=ElevenAcademy;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<ElevenDbContext>((sp, options) =>
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ElevenDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(maxRetryCount: 3);
            })
            .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddDataProtection();
        services.AddMemoryCache();

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 8;
            // Non-alphanumeric characters are not strictly required to reduce friction for students
            // on mobile/Arabic keyboards while maintaining entropy through minimum length (8) and digit/upper/lower requirements.
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.User.RequireUniqueEmail = true;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
        })
        .AddRoles<ApplicationRole>()
        .AddRoleManager<RoleManager<ApplicationRole>>()
        .AddEntityFrameworkStores<ElevenDbContext>()
        .AddDefaultTokenProviders();

        var jwtSection = configuration.GetSection("Jwt");
        var jwtKey = jwtSection["Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            throw new InvalidOperationException("Jwt:Key is not configured or is less than 32 bytes.");
        }
        var jwtIssuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var jwtAudience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = !environment.IsDevelopment();
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var userIdStr = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                    if (!Guid.TryParse(userIdStr, out var userId))
                    {
                        context.Fail("Invalid user identifier in token.");
                        return;
                    }

                    var memoryCache = context.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
                    var cacheKey = $"user_active:{userId}";

                    if (!memoryCache.TryGetValue<(bool Exists, bool IsInactiveOrDeleted, string? SecurityStamp)>(cacheKey, out var cachedState))
                    {
                        var dbContext = context.HttpContext.RequestServices.GetRequiredService<ElevenDbContext>();
                        var user = await dbContext.Users
                            .AsNoTracking()
                            .IgnoreQueryFilters()
                            .Where(u => u.Id == userId)
                            .Select(u => new { u.IsActive, u.IsDeleted, u.EmailConfirmed, u.SecurityStamp })
                            .FirstOrDefaultAsync();

                        cachedState = user is null
                            ? (false, false, null)
                            : (true, !user.IsActive || user.IsDeleted || !user.EmailConfirmed, user.SecurityStamp);
                        if (user?.EmailConfirmed == true)
                            memoryCache.Set(cacheKey, cachedState, TimeSpan.FromSeconds(30));
                    }

                    var tokenStamp = context.Principal?.FindFirst("sec_stamp")?.Value;
                    if (cachedState.IsInactiveOrDeleted || (tokenStamp is not null && (!cachedState.Exists || !string.Equals(tokenStamp, cachedState.SecurityStamp, StringComparison.Ordinal))))
                    {
                        context.Fail("User account is inactive, deleted, or token security stamp is invalid.");
                    }
                }
            };
        });

        services.AddAuthorization();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider, Eleven.Infrastructure.Authorization.PermissionPolicyProvider>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Eleven.Infrastructure.Authorization.PermissionAuthorizationHandler>();

        services.Configure<GoogleAuthOptions>(configuration.GetSection(GoogleAuthOptions.SectionName));
        services.AddScoped<IGoogleAuthValidator, GoogleAuthValidator>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IAdminRoleService, AdminRoleService>();

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));

        services.AddOptions<AcademyOptions>()
            .Bind(configuration.GetSection(AcademyOptions.SectionName))
            .Validate(options =>
            {
                try
                {
                    AcademyOptions.FindTimeZone(options.TimeZone);
                    return true;
                }
                catch
                {
                    return false;
                }
            }, "Academy:TimeZone must be a valid system time zone identifier.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<UploadPolicyOptions>, UploadPolicyOptionsValidator>();
        services.AddOptions<UploadPolicyOptions>()
            .Bind(configuration.GetSection(UploadPolicyOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<AttendanceOptions>()
            .Bind(configuration.GetSection(AttendanceOptions.SectionName))
            .Validate(
                o => o.InstructorEditWindowDays >= 0,
                "Attendance:InstructorEditWindowDays must be 0 or greater.")
            .ValidateOnStart();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        services.AddScoped<IPaymentGateway, CashPaymentGateway>();
        services.AddScoped<ILiveSessionProvider, NoOpLiveSessionProvider>();
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationJobOptions>, NotificationJobOptionsValidator>();
        services.AddOptions<NotificationJobOptions>()
            .Bind(configuration.GetSection(NotificationJobOptions.SectionName))
            .ValidateOnStart();
        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddScoped<INotificationSender, LoggingNotificationSender>();
        services.AddScoped<ISiteSettingService, SiteSettingService>();
        services.AddScoped<IGalleryService, GalleryService>();
        services.AddScoped<ITestimonialService, TestimonialService>();
        services.AddScoped<IFaqService, FaqService>();
        services.AddScoped<IDisplayOrderReorderer, DisplayOrderReorderer>();
        services.AddScoped<IEntityImageUploadService, EntityImageUploadService>();
        services.AddScoped<IInstructorService, InstructorService>();
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.AddScoped<ISeedDataService, SeedDataService>();
        services.AddCatalogServices();
        services.AddHostedService<Eleven.Infrastructure.Catalog.Enrollments.OverdueDetectionHostedService>();
        services.AddHostedService<InstallmentNotificationHostedService>();
        if (configuration.GetValue("Admissions:WorkerEnabled", true))
            services.AddHostedService<AdmissionWorker>();

        return services;
    }
}
