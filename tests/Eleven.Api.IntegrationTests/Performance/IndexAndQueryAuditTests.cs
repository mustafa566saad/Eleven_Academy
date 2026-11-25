using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Domain.Auditing;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Performance;

[Collection("IntegrationTests")]
public class IndexAndQueryAuditTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    private static string BuildJwt(IConfiguration config, Guid userId, string email, string role, params string[] permissions)
    {
        var jwt = config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, role)
        };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static bool HasLeadingColumns(IReadOnlyList<IReadOnlyProperty> indexedProps, IReadOnlyList<string> expectedNames)
    {
        if (indexedProps.Count < expectedNames.Count)
        {
            return false;
        }

        for (var i = 0; i < expectedNames.Count; i++)
        {
            if (!string.Equals(indexedProps[i].Name, expectedNames[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EntityHasCoveringIndex(IEntityType entityType, IReadOnlyList<string> propertyNames)
    {
        var pk = entityType.FindPrimaryKey();
        if (pk is not null && HasLeadingColumns(pk.Properties, propertyNames))
        {
            return true;
        }

        return entityType.GetIndexes().Any(idx => HasLeadingColumns(idx.Properties, propertyNames));
    }

    [Fact]
    public void ForeignKeyIndexAudit_AllDomainForeignKeys_AreCoveredByIndexOrPrimaryKey()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var missingFkIndexes = new List<string>();

        foreach (var entityType in db.Model.GetEntityTypes())
        {
            if (entityType.ClrType.Namespace?.StartsWith("Microsoft.AspNetCore.Identity", StringComparison.Ordinal) == true)
            {
                continue;
            }

            foreach (var fk in entityType.GetForeignKeys())
            {
                var fkPropNames = fk.Properties.Select(p => p.Name).ToList();
                if (!EntityHasCoveringIndex(entityType, fkPropNames))
                {
                    missingFkIndexes.Add($"{entityType.ClrType.Name}({string.Join(", ", fkPropNames)})");
                }
            }
        }

        missingFkIndexes.Should().BeEmpty("every foreign key on domain entities must have a covering index or PK");
    }

    [Fact]
    public void CriticalFilterColumnsAudit_AllHighTrafficIndexes_Exist()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var requiredIndexes = new (Type EntityType, string[] Columns)[]
        {
            (typeof(Enrollment), [nameof(Enrollment.Status)]),
            (typeof(Enrollment), [nameof(Enrollment.CohortId)]),
            (typeof(Installment), [nameof(Installment.Status), nameof(Installment.DueDate)]),
            (typeof(Payment), [nameof(Payment.ReceivedAt)]),
            (typeof(Evaluation), [nameof(Evaluation.StudentId), nameof(Evaluation.IsVisible), nameof(Evaluation.EvaluationDate)]),
            (typeof(Notification), [nameof(Notification.UserId), nameof(Notification.IsRead), nameof(Notification.CreatedAt)]),
            (typeof(AuditLog), [nameof(AuditLog.OccurredAt)])
        };

        var missing = new List<string>();
        foreach (var (clrType, columns) in requiredIndexes)
        {
            var entityType = db.Model.FindEntityType(clrType);
            entityType.Should().NotBeNull($"entity {clrType.Name} should exist in model");

            if (!EntityHasCoveringIndex(entityType!, columns))
            {
                missing.Add($"{clrType.Name}({string.Join(", ", columns)})");
            }
        }

        missing.Should().BeEmpty("all high-traffic filter columns must have supporting indexes");
    }

    [Fact]
    public async Task NPlusOneRegressionCheck_CoreEndpoints_ExecuteConstantSqlQueryCount()
    {
        var counter = new SqlQueryCounterInterceptor();
        using var instrumentedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.ConfigureDbContext<ElevenDbContext>(options => options.AddInterceptors(counter));
            });
        });

        using var client = instrumentedFactory.CreateClient();
        var config = instrumentedFactory.Services.GetRequiredService<IConfiguration>();

        Guid studentId;
        var adminId = Guid.NewGuid();

        using (var scope = instrumentedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

            var student = await ReportsTestData.SeedStudentAsync(db, $"perf_s_{Guid.NewGuid():N}@e.a");
            studentId = student.Id;

            async Task SeedItemBatchAsync(int index)
            {
                var course = await ReportsTestData.SeedCourseAsync(
                    db, $"perf_c_{index}_{Guid.NewGuid():N}", $"Perf Course {index}", $"دورة {index}", isPublished: true);
                var cohort = await ReportsTestData.SeedCohortAsync(
                    db, course.Id, $"PERF-{index}-{Guid.NewGuid():N}"[..16], CohortStatus.Open);
                var plan = await ReportsTestData.SeedPricingPlanAsync(db, course.Id, 1000m);
                var st = index == 1
                    ? student
                    : await ReportsTestData.SeedStudentAsync(db, $"perf_st_{index}_{Guid.NewGuid():N}@e.a");
                await ReportsTestData.SeedEnrollmentAsync(db, st.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
                await NotificationTestData.SeedNotificationAsync(db, studentId, title: $"Perf Notif {index}");
                db.AuditLogs.Add(new AuditLog
                {
                    EntityName = "Course",
                    EntityId = course.Id.ToString(),
                    Action = AuditAction.Created,
                    ChangedBy = adminId.ToString(),
                    OccurredAt = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // Seed 1 item
            await SeedItemBatchAsync(1);

            var adminJwt = BuildJwt(config, adminId, "perf_admin@e.a", Roles.Admin, Permissions.EnrollmentsRead, Permissions.AuditRead);
            var studentJwt = BuildJwt(config, studentId, student.Email!, Roles.Student);

            var endpoints = new (string Url, string? Jwt)[]
            {
                ("/api/v1/courses?page=1&pageSize=20", null),
                ("/api/v1/admin/enrollments?page=1&pageSize=20", adminJwt),
                ("/api/v1/me/notifications?page=1&pageSize=20", studentJwt),
                ($"/api/v1/admin/audit-logs?changedBy={adminId}&page=1&pageSize=20", adminJwt)
            };

            async Task<int> MeasureAsync(string url, string? jwt)
            {
                client.DefaultRequestHeaders.Authorization = jwt is null
                    ? null
                    : new AuthenticationHeaderValue("Bearer", jwt);
                counter.Reset();
                var resp = await client.GetAsync(url);
                resp.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url} should succeed");
                return counter.Count;
            }

            // Warm up EF caches
            foreach (var (url, jwt) in endpoints)
            {
                await MeasureAsync(url, jwt);
            }

            // Measure with 1 item
            var countsWithOne = new Dictionary<string, int>();
            foreach (var (url, jwt) in endpoints)
            {
                countsWithOne[url] = await MeasureAsync(url, jwt);
                countsWithOne[url].Should().BeGreaterThan(0);
            }

            // Seed 4 more items (total 5 items per endpoint)
            for (var i = 2; i <= 5; i++)
            {
                await SeedItemBatchAsync(i);
            }

            // Measure with 5 items -> must execute the EXACT same constant SQL query count
            foreach (var (url, jwt) in endpoints)
            {
                var countWithFive = await MeasureAsync(url, jwt);
                countWithFive.Should().Be(countsWithOne[url], $"GET {url} must not suffer from N+1 queries");
            }
        }
    }

    private sealed class SqlQueryCounterInterceptor : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Reset() => Interlocked.Exchange(ref _count, 0);

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Interlocked.Increment(ref _count);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            Interlocked.Increment(ref _count);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
