using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class PortalSchemaIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task Migration_AppliesCleanly_AndPortalTablesExist()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var tableNames = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();

        tableNames.Should().Contain("Materials");
        tableNames.Should().Contain("Assignments");
        tableNames.Should().Contain("AssignmentAttachments");
        tableNames.Should().Contain("Submissions");
        tableNames.Should().Contain("SubmissionAttachments");
    }

    [Fact]
    public async Task Submissions_TwoAttemptsSucceed_DuplicateAttemptNumberBlockedByDbUniqueIndex()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"portal_course_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}");
        var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id, title: "Test Assignment");
        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"student_{Guid.NewGuid():N}@eleven.academy");

        // 1. Attempt 1 succeeds
        var sub1 = await PortalTestData.SeedSubmissionAsync(
            db, assignment.Id, student.Id, attemptNumber: 1, status: SubmissionStatus.Submitted);
        sub1.Id.Should().NotBeEmpty();
        sub1.AttemptNumber.Should().Be(1);

        // 2. Attempt 2 for the same student & assignment succeeds
        var sub2 = await PortalTestData.SeedSubmissionAsync(
            db, assignment.Id, student.Id, attemptNumber: 2, status: SubmissionStatus.Submitted);
        sub2.Id.Should().NotBeEmpty();
        sub2.AttemptNumber.Should().Be(2);

        // 3. Duplicate attempt number (attempt 1 again) is blocked by the unique index
        var duplicateSub = new Submission
        {
            Id = Guid.NewGuid(),
            AssignmentId = assignment.Id,
            StudentId = student.Id,
            AttemptNumber = 1,
            Status = SubmissionStatus.Submitted,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Submissions.Add(duplicateSub);

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task CleanDb_AdminHasAll4Codes_InstructorHas3Codes()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Admin);
        adminRole.Should().NotBeNull();

        var instructorRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Instructor);
        instructorRole.Should().NotBeNull();

        var adminPermissions = await (
            from rp in db.RolePermissions
            join p in db.Permissions on rp.PermissionId equals p.Id
            where rp.RoleId == adminRole!.Id
            select p.Code
        ).ToListAsync();

        var instructorPermissions = await (
            from rp in db.RolePermissions
            join p in db.Permissions on rp.PermissionId equals p.Id
            where rp.RoleId == instructorRole!.Id
            select p.Code
        ).ToListAsync();

        // Admin has all 4 codes
        adminPermissions.Should().Contain(Permissions.MaterialsManage);
        adminPermissions.Should().Contain(Permissions.AssignmentsManage);
        adminPermissions.Should().Contain(Permissions.SubmissionsGrade);
        adminPermissions.Should().Contain(Permissions.CohortsAccessAny);

        // Instructor has 3 codes, not cohorts.access.any
        instructorPermissions.Should().Contain(Permissions.MaterialsManage);
        instructorPermissions.Should().Contain(Permissions.AssignmentsManage);
        instructorPermissions.Should().Contain(Permissions.SubmissionsGrade);
        instructorPermissions.Should().NotContain(Permissions.CohortsAccessAny);
    }

    [Fact]
    public async Task DbSeeded_GrantsAppearOnce_RemovingGrantFromInstructorAndReseedingKeepsItRemoved()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        var instructorRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Instructor);
        instructorRole.Should().NotBeNull();

        var materialsManagePerm = await db.Permissions.FirstOrDefaultAsync(p => p.Code == Permissions.MaterialsManage);
        materialsManagePerm.Should().NotBeNull();

        // 1. Grants appear once (no duplicate role-permissions)
        var count = await db.RolePermissions.CountAsync(
            rp => rp.RoleId == instructorRole!.Id && rp.PermissionId == materialsManagePerm!.Id);
        count.Should().Be(1);

        // 2. Remove the grant from Instructor
        var grant = await db.RolePermissions.FirstOrDefaultAsync(
            rp => rp.RoleId == instructorRole!.Id && rp.PermissionId == materialsManagePerm!.Id);
        if (grant is not null)
        {
            db.RolePermissions.Remove(grant);
            await db.SaveChangesAsync();
        }

        // Verify removed
        var hasGrantAfterRemoval = await db.RolePermissions.AnyAsync(
            rp => rp.RoleId == instructorRole!.Id && rp.PermissionId == materialsManagePerm!.Id);
        hasGrantAfterRemoval.Should().BeFalse();

        // 3. Re-run DbSeeder
        await DbSeeder.SeedAsync(sp);

        // 4. Verify that the removed grant stays removed
        var hasGrantAfterReseed = await db.RolePermissions.AnyAsync(
            rp => rp.RoleId == instructorRole!.Id && rp.PermissionId == materialsManagePerm!.Id);
        hasGrantAfterReseed.Should().BeFalse();

        // Cleanup: restore grant so other tests are unaffected
        db.RolePermissions.Add(new RolePermission
        {
            RoleId = instructorRole!.Id,
            PermissionId = materialsManagePerm!.Id
        });
        await db.SaveChangesAsync();
    }
}
