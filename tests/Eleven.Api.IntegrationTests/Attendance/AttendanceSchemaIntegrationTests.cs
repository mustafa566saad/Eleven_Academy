using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Options;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class AttendanceSchemaIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task Migration_AppliesCleanly_AndAttendanceRecordsTableAndIndexesExist()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var tableNames = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();

        tableNames.Should().Contain("AttendanceRecords");

        var indexNames = await db.Database
            .SqlQueryRaw<string>(
                "SELECT name FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AttendanceRecords') AND name IS NOT NULL")
            .ToListAsync();

        indexNames.Should().Contain("IX_AttendanceRecords_SessionId_StudentId");
        indexNames.Should().Contain("IX_AttendanceRecords_SessionId");
        indexNames.Should().Contain("IX_AttendanceRecords_StudentId");
        indexNames.Should().Contain("IX_AttendanceRecords_IsDeleted");

        var options = scope.ServiceProvider.GetRequiredService<IOptions<AttendanceOptions>>().Value;
        options.InstructorEditWindowDays.Should().Be(7);
    }

    [Fact]
    public async Task AttendanceRecords_DuplicateNonDeletedBlocked_SoftDeleteAllowsNewRecord()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_course_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ATT_{Guid.NewGuid():N}");
        var startsAt = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohort.Id, startsAt);
        var (student, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohort.Id);

        var first = await AttendanceTestData.SeedRecordAsync(
            db,
            session.Id,
            student.Id,
            AttendanceStatus.Present,
            markedBy: "instructor-1",
            markedAt: startsAt.AddMinutes(5));

        var duplicate = new AttendanceRecord
        {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            StudentId = student.Id,
            Status = AttendanceStatus.Absent,
            MarkedBy = "instructor-1",
            MarkedAt = startsAt.AddMinutes(10)
        };
        db.AttendanceRecords.Add(duplicate);

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();

        db.Entry(duplicate).State = EntityState.Detached;

        first.IsDeleted = true;
        first.DeletedAt = startsAt.AddMinutes(15);
        await db.SaveChangesAsync();

        var replacement = await AttendanceTestData.SeedRecordAsync(
            db,
            session.Id,
            student.Id,
            AttendanceStatus.Late,
            markedBy: "instructor-1",
            markedAt: startsAt.AddMinutes(20));

        replacement.Id.Should().NotBeEmpty();
        replacement.Id.Should().NotBe(first.Id);
    }

    [Fact]
    public async Task Seeder_CleanDbAndPreSeeded_GrantsMatchSpecAndRemovedGrantStaysRemoved()
    {
        using var baseScope = _factory.Services.CreateScope();
        var baseDb = baseScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var baseConnectionString = baseDb.Database.GetConnectionString()!;
        var builder = new SqlConnectionStringBuilder(baseConnectionString)
        {
            InitialCatalog = $"ElevenAcademy_M7T2_{Guid.NewGuid():N}"
        };

        using var ephemeralFactory = _factory.WithWebHostBuilder(webBuilder =>
            webBuilder.UseSetting("ConnectionStrings:Default", builder.ConnectionString));

        // Creating a client starts the host (applying migrations + clean-DB DbSeeder.SeedAsync)
        using var _ = ephemeralFactory.CreateClient();
        using var scope = ephemeralFactory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        try
        {
            var m7Codes = new[]
            {
                Permissions.AttendanceMark,
                Permissions.AttendanceRead,
                Permissions.AttendanceOverride
            };

            async Task<List<string>> GetRoleM7CodesAsync(string roleName) =>
                await (
                    from rp in db.RolePermissions
                    join r in db.Roles on rp.RoleId equals r.Id
                    join p in db.Permissions on rp.PermissionId equals p.Id
                    where r.Name == roleName && m7Codes.Contains(p.Code)
                    select p.Code
                ).ToListAsync();

            // 1. Clean DB grants
            var adminCodesClean = await GetRoleM7CodesAsync(Roles.Admin);
            adminCodesClean.Should().BeEquivalentTo(m7Codes);

            var instructorCodesClean = await GetRoleM7CodesAsync(Roles.Instructor);
            instructorCodesClean.Should().BeEquivalentTo([Permissions.AttendanceMark]);

            var studentCodesClean = await GetRoleM7CodesAsync(Roles.Student);
            studentCodesClean.Should().BeEmpty();

            // 2. Simulate a DB seeded before M7-T2 (permissions rows not yet present)
            var m7Permissions = await db.Permissions.Where(p => m7Codes.Contains(p.Code)).ToListAsync();
            var m7PermissionIds = m7Permissions.Select(p => p.Id).ToList();
            await db.RolePermissions.Where(rp => m7PermissionIds.Contains(rp.PermissionId)).ExecuteDeleteAsync();
            await db.Permissions.Where(p => m7PermissionIds.Contains(p.Id)).ExecuteDeleteAsync();
            db.ChangeTracker.Clear();

            await DbSeeder.SeedAsync(sp);
            await DbSeeder.SeedAsync(sp); // Idempotency check

            (await GetRoleM7CodesAsync(Roles.Admin)).Should().BeEquivalentTo(m7Codes);
            (await GetRoleM7CodesAsync(Roles.Instructor)).Should().BeEquivalentTo([Permissions.AttendanceMark]);
            (await GetRoleM7CodesAsync(Roles.Student)).Should().BeEmpty();

            var instructorRole = await db.Roles.FirstAsync(r => r.Name == Roles.Instructor);
            var markPermission = await db.Permissions.FirstAsync(p => p.Code == Permissions.AttendanceMark);
            var grantCount = await db.RolePermissions.CountAsync(
                rp => rp.RoleId == instructorRole.Id && rp.PermissionId == markPermission.Id);
            grantCount.Should().Be(1);

            // 3. Removing attendance.mark from Instructor stays removed across re-seeds
            await db.RolePermissions
                .Where(rp => rp.RoleId == instructorRole.Id && rp.PermissionId == markPermission.Id)
                .ExecuteDeleteAsync();

            await DbSeeder.SeedAsync(sp);

            var existsAfterReseed = await db.RolePermissions.AnyAsync(
                rp => rp.RoleId == instructorRole.Id && rp.PermissionId == markPermission.Id);
            existsAfterReseed.Should().BeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
