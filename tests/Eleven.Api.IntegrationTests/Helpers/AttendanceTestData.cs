using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class AttendanceTestData
{
    public static Task<Session> SeedLiveSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt = null,
        string title = "Live Session",
        int displayOrder = 1,
        CancellationToken ct = default) =>
        SeedSessionAsync(db, cohortId, SessionType.Live, startsAt, endsAt, title, displayOrder, ct);

    public static Task<Session> SeedInPersonSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt = null,
        string title = "In-Person Session",
        int displayOrder = 1,
        CancellationToken ct = default) =>
        SeedSessionAsync(db, cohortId, SessionType.InPerson, startsAt, endsAt, title, displayOrder, ct);

    public static Task<Session> SeedRecordedSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        string title = "Recorded Session",
        int displayOrder = 1,
        CancellationToken ct = default) =>
        SeedSessionAsync(
            db,
            cohortId,
            SessionType.Recorded,
            startsAt ?? DateTimeOffset.UtcNow,
            endsAt,
            title,
            displayOrder,
            ct);

    public static async Task<Session> SeedSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt = null,
        string title = "Test Session",
        int displayOrder = 1,
        CancellationToken ct = default)
    {
        var session = new Session
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title,
            Type = type,
            StartsAt = startsAt,
            EndsAt = endsAt ?? startsAt.AddHours(2),
            DisplayOrder = displayOrder,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
        return session;
    }

    public static async Task<(ApplicationUser Student, Enrollment Enrollment)> SeedActiveStudentEnrollmentAsync(
        ElevenDbContext db,
        Guid cohortId,
        string? email = null,
        Guid? planId = null,
        CancellationToken ct = default)
    {
        var student = await EnrollmentTestData.SeedStudentUserAsync(
            db,
            email ?? $"att_student_{Guid.NewGuid():N}@eleven.academy",
            ct);

        var studentRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Student, ct);
        if (studentRole is not null)
        {
            var hasRole = await db.UserRoles.AnyAsync(
                ur => ur.UserId == student.Id && ur.RoleId == studentRole.Id,
                ct);
            if (!hasRole)
            {
                db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = studentRole.Id });
                await db.SaveChangesAsync(ct);
            }
        }

        if (planId is null)
        {
            var cohort = await db.Cohorts.FindAsync([cohortId], ct);
            var courseId = cohort?.CourseId ?? Guid.NewGuid();
            var plan = new PricingPlan
            {
                Id = Guid.NewGuid(),
                CourseId = courseId,
                Type = PricingPlanType.Full,
                Price = 1000m,
                InstallmentsCount = 1,
                IsActive = true
            };
            db.PricingPlans.Add(plan);
            await db.SaveChangesAsync(ct);
            planId = plan.Id;
        }

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohortId,
            planId.Value,
            EnrollmentStatus.Active,
            ct: ct);

        return (student, enrollment);
    }

    public static async Task<AttendanceRecord> SeedRecordAsync(
        ElevenDbContext db,
        Guid sessionId,
        Guid studentId,
        AttendanceStatus status = AttendanceStatus.Present,
        string? notes = null,
        string markedBy = "instructor",
        DateTimeOffset? markedAt = null,
        string? updatedBy = null,
        DateTimeOffset? updatedAt = null,
        CancellationToken ct = default)
    {
        var record = new AttendanceRecord
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            StudentId = studentId,
            Status = status,
            Notes = notes,
            MarkedBy = markedBy,
            MarkedAt = markedAt ?? DateTimeOffset.UtcNow,
            UpdatedBy = updatedBy,
            UpdatedAt = updatedAt
        };

        db.AttendanceRecords.Add(record);
        await db.SaveChangesAsync(ct);
        return record;
    }
}
