using System.Net;
using System.Globalization;
using System.Resources;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Eleven.Api.Configuration;
using Eleven.Api.Health;
using Eleven.Api.Middleware;
using Eleven.Api.Services;
using Eleven.Application;
using Eleven.Application.Common.Interfaces;
using Eleven.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog
builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration.ReadFrom.Configuration(context.Configuration);
});

// Add Clean Architecture layers
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);

// Add API layer services
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, HttpContextCurrentUserService>();
builder.Services.AddScoped<ILanguageContext, LanguageContext>();

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        var originalFactory = options.InvalidModelStateResponseFactory;
        options.InvalidModelStateResponseFactory = context =>
        {
            var isOversize = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Any(e => e.ErrorMessage.Contains("limit", StringComparison.OrdinalIgnoreCase) ||
                          e.ErrorMessage.Contains("too large", StringComparison.OrdinalIgnoreCase) ||
                          e.Exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } ||
                          e.Exception is InvalidDataException);

            if (isOversize)
            {
                var problemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status413PayloadTooLarge,
                    Title = "Payload Too Large",
                    Detail = "The uploaded file exceeds the maximum allowed size.",
                    Instance = context.HttpContext.Request.Path
                };
                return new ObjectResult(problemDetails)
                {
                    StatusCode = StatusCodes.Status413PayloadTooLarge,
                    ContentTypes = { "application/problem+json" }
                };
            }

            return originalFactory(context);
        };
    });

// Configure API Versioning
builder.Services.AddApiVersioning(options =>
{
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
}).AddMvc().AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
});

// Configure OpenAPI / Swagger
builder.Services.AddSwaggerDocumentation();

// Configure CORS
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
if (corsOrigins is null || corsOrigins.Length == 0)
{
    throw new InvalidOperationException("Cors:AllowedOrigins must be configured with at least one origin.");
}
var invalidCorsOrigin = corsOrigins.FirstOrDefault(o =>
    string.IsNullOrWhiteSpace(o) || o.Equals("*", StringComparison.Ordinal));
if (invalidCorsOrigin is not null)
{
    throw new InvalidOperationException(
        $"Cors:AllowedOrigins contains an invalid entry '{invalidCorsOrigin}'. Wildcard '*' and blank entries are not permitted.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(corsOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("Retry-After")
              .AllowCredentials();
    });
});

// Configure Forwarded Headers
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    var knownProxies = builder.Configuration.GetSection("Forwarded:KnownProxies").Get<string[]>()
        ?? builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>()
        ?? [];
    foreach (var proxy in knownProxies)
    {
        if (IPAddress.TryParse(proxy, out var ip))
        {
            options.KnownProxies.Add(ip);
        }
    }

    var knownNetworks = builder.Configuration.GetSection("Forwarded:KnownNetworks").Get<string[]>()
        ?? builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>()
        ?? [];
    foreach (var network in knownNetworks)
    {
        if (System.Net.IPNetwork.TryParse(network, out var ipNetwork))
        {
            options.KnownIPNetworks.Add(ipNetwork);
        }
    }
});

var limits = builder.Configuration.GetSection("RateLimiting");
var authPermitLimit = limits.GetValue("AuthPermitLimit", 5);
var window = TimeSpan.FromMinutes(limits.GetValue("AuthWindowMinutes", 1));
var rateMessages = new ResourceManager("Eleven.Api.Resources.RateLimit", typeof(Program).Assembly);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (rejection, cancellationToken) =>
    {
        var http = rejection.HttpContext;
        // Sliding windows may omit an estimate. A full window is a conservative fallback.
        var delay = rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? retryAfter : window;
        http.Response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(delay.TotalSeconds))
            .ToString(CultureInfo.InvariantCulture);

        var language = http.RequestServices.GetRequiredService<ILanguageContext>().Language;
        var culture = CultureInfo.GetCultureInfo(language);
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = rateMessages.GetString("Title", culture),
            Detail = rateMessages.GetString("Detail", culture),
            Instance = http.Request.Path
        };
        await http.Response.WriteAsJsonAsync(problem, options: null,
            contentType: "application/problem+json", cancellationToken: cancellationToken);
    };

    AddAuthPolicy("auth", authPermitLimit);
    AddAuthPolicy("auth-login", limits.GetValue("LoginPermitLimit", authPermitLimit));
    AddAuthPolicy("auth-refresh", limits.GetValue("RefreshPermitLimit", 10));
    AddAuthPolicy("auth-forgot-password", limits.GetValue("ForgotPasswordPermitLimit", 3));
    AddAuthPolicy("auth-email", authPermitLimit * 2);

    void AddAuthPolicy(string name, int permitLimit)
    {
        if (permitLimit <= 0 || window <= TimeSpan.Zero)
            throw new InvalidOperationException($"Invalid rate limit for {name}.");

        options.AddPolicy(name, http => RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: (name, http.Connection.RemoteIpAddress?.ToString() ?? "anonymous"),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                SegmentsPerWindow = 2,
                QueueLimit = 0
            }));
    }
});

// Configure Health Checks
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("API is running"), tags: ["liveness"])
    .AddCheck<DatabaseHealthCheck>("database", tags: ["readiness"]);

var app = builder.Build();

// Global Exception Handler Middleware (RFC 7807 ProblemDetails)
app.UseMiddleware<GlobalExceptionMiddleware>();

// Baseline HTTP Security Headers
app.UseMiddleware<SecurityHeadersMiddleware>();

// Serilog Request Logging
app.UseSerilogRequestLogging();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Eleven Academy API v1");
    });

    // Auto-redirect root URL to Swagger UI in development
    app.MapGet("/", () => Results.Redirect("/swagger"));
}

app.UseHttpsRedirection();

// Resolve language from query (?lang=) or Accept-Language header
app.UseMiddleware<LanguageResolutionMiddleware>();

app.UseCors("AllowFrontend");

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Health Check Endpoint
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var response = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
                duration = e.Value.Duration.ToString()
            }),
            totalDuration = report.TotalDuration.ToString()
        };
        await context.Response.WriteAsJsonAsync(response);
    }
});

app.MapControllers();

// Seed initial identity and dynamic RBAC permissions (auto-migrates only when Database:AutoMigrate=true or in Development/Testing)
var autoMigrate = app.Configuration.GetValue<bool?>("Database:AutoMigrate")
    ?? (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"));
if (autoMigrate)
{
    await Eleven.Infrastructure.Persistence.DbSeeder.SeedAsync(app.Services);
}

if (app.Configuration.GetValue<bool>("Seeding:DemoDataEnabled"))
{
    using var seedScope = app.Services.CreateScope();
    var seedDataService = seedScope.ServiceProvider.GetRequiredService<ISeedDataService>();
    await seedDataService.SeedDemoDataAsync();
}

app.Run();
