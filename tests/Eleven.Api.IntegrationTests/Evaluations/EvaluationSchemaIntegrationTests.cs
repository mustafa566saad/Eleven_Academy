using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class EvaluationSchemaIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task Migration_AppliesCleanly_AndEvaluationTablesExist()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var tableNames = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();

        tableNames.Should().Contain("EvaluationRubrics");
        tableNames.Should().Contain("EvaluationCriteria");
        tableNames.Should().Contain("EvaluationCriterionTranslations");
        tableNames.Should().Contain("Evaluations");
        tableNames.Should().Contain("EvaluationScores");
    }

    [Fact]
    public async Task Seeder_CleanDbAndPreSeeded_GrantsM8PermissionsOnceAndKeepsRevokedRemoved()
    {
        using var baseScope = _factory.Services.CreateScope();
        var baseDb = baseScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var builder = new SqlConnectionStringBuilder(baseDb.Database.GetConnectionString()!)
        {
            InitialCatalog = $"ElevenAcademy_M8T2_{Guid.NewGuid():N}"
        };

        using var ephemeralFactory = _factory.WithWebHostBuilder(webBuilder =>
            webBuilder.UseSetting("ConnectionStrings:Default", builder.ConnectionString));

        using var _ = ephemeralFactory.CreateClient();
        using var scope = ephemeralFactory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        try
        {
            var m8Codes = new[] { Permissions.RubricsManage, Permissions.EvaluationsManage };

            async Task<List<string>> GetRoleM8CodesAsync(string roleName) =>
                await (
                    from rp in db.RolePermissions
                    join r in db.Roles on rp.RoleId equals r.Id
                    join p in db.Permissions on rp.PermissionId equals p.Id
                    where r.Name == roleName && m8Codes.Contains(p.Code)
                    select p.Code
                ).ToListAsync();

            // Clean DB grants
            (await GetRoleM8CodesAsync(Roles.Admin)).Should().BeEquivalentTo(m8Codes);
            (await GetRoleM8CodesAsync(Roles.SuperAdmin)).Should().BeEquivalentTo(m8Codes);
            (await GetRoleM8CodesAsync(Roles.Instructor)).Should().BeEquivalentTo([Permissions.EvaluationsManage]);
            (await GetRoleM8CodesAsync(Roles.Student)).Should().BeEmpty();

            // Simulate pre-M8 seeded DB: remove M8 permissions and re-seed twice
            var perms = await db.Permissions.Where(p => m8Codes.Contains(p.Code)).ToListAsync();
            var permIds = perms.Select(p => p.Id).ToList();
            await db.RolePermissions.Where(rp => permIds.Contains(rp.PermissionId)).ExecuteDeleteAsync();
            await db.Permissions.Where(p => permIds.Contains(p.Id)).ExecuteDeleteAsync();
            db.ChangeTracker.Clear();

            await DbSeeder.SeedAsync(sp);
            await DbSeeder.SeedAsync(sp);

            (await GetRoleM8CodesAsync(Roles.Admin)).Should().BeEquivalentTo(m8Codes);
            (await GetRoleM8CodesAsync(Roles.Instructor)).Should().BeEquivalentTo([Permissions.EvaluationsManage]);

            // Revoke evaluations.manage from Instructor -> stays removed across re-seeds
            var instructorRole = await db.Roles.FirstAsync(r => r.Name == Roles.Instructor);
            var evalPerm = await db.Permissions.FirstAsync(p => p.Code == Permissions.EvaluationsManage);
            await db.RolePermissions
                .Where(rp => rp.RoleId == instructorRole.Id && rp.PermissionId == evalPerm.Id)
                .ExecuteDeleteAsync();

            await DbSeeder.SeedAsync(sp);

            var stillRevoked = !await db.RolePermissions.AnyAsync(
                rp => rp.RoleId == instructorRole.Id && rp.PermissionId == evalPerm.Id);
            stillRevoked.Should().BeTrue();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
