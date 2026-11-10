using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class CatalogTestData
{
    public static Course CreateCourse(
        string slug = "test-course",
        string titleAr = "دورة تجريبية",
        string titleEn = "Test Course",
        bool isPublished = true,
        int displayOrder = 1)
    {
        var course = new Course
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            DisplayOrder = displayOrder,
            IsPublished = isPublished,
            Translations = new List<CourseTranslation>
            {
                new()
                {
                    LanguageCode = "ar",
                    Title = titleAr,
                    Description = "وصف تجريبي للدورة",
                    ShortDescription = "وصف موجز",
                    WhatYouLearn = "ما ستتعلمه في هذه الدورة"
                },
                new()
                {
                    LanguageCode = "en",
                    Title = titleEn,
                    Description = "Test course description",
                    ShortDescription = "Short summary",
                    WhatYouLearn = "What you will learn in this course"
                }
            }
        };

        return course;
    }

    public static async Task<Course> SeedCourseAsync(
        ElevenDbContext db,
        string slug = "test-course",
        string titleAr = "دورة تجريبية",
        string titleEn = "Test Course",
        bool isPublished = true,
        int displayOrder = 1,
        CancellationToken ct = default)
    {
        var course = CreateCourse(slug, titleAr, titleEn, isPublished, displayOrder);
        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        return course;
    }

    public static Cohort CreateCohort(
        Guid courseId,
        string code = "COH-01",
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        int? capacity = 20,
        CohortStatus status = CohortStatus.Draft,
        string? location = "Online",
        string? notes = "Initial cohort")
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return new Cohort
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Code = code,
            StartDate = startDate ?? today,
            EndDate = endDate ?? today.AddMonths(2),
            Capacity = capacity,
            Status = status,
            Location = location,
            Notes = notes
        };
    }

    public static async Task<Cohort> SeedCohortAsync(
        ElevenDbContext db,
        Guid courseId,
        string code = "COH-01",
        int enrolledCount = 0,
        CohortStatus status = CohortStatus.Draft,
        int? capacity = 20,
        CancellationToken ct = default)
    {
        var cohort = CreateCohort(courseId, code: code, status: status, capacity: capacity);
        db.Cohorts.Add(cohort);

        if (enrolledCount > 0)
        {
            db.Entry(cohort).Property(c => c.EnrolledCount).CurrentValue = enrolledCount;
        }

        await db.SaveChangesAsync(ct);
        return cohort;
    }

    public static Session CreateSession(
        Guid cohortId,
        string title = "Session 1",
        SessionType type = SessionType.Live,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        string? meetingLink = "https://meet.google.com/xyz",
        int displayOrder = 1)
    {
        var now = DateTimeOffset.UtcNow;
        return new Session
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title,
            Description = "Introduction and overview",
            Type = type,
            StartsAt = startsAt ?? now.AddDays(1),
            EndsAt = endsAt ?? now.AddDays(1).AddHours(2),
            MeetingLink = meetingLink,
            DisplayOrder = displayOrder
        };
    }

    public static async Task<Session> SeedSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        string title = "Session 1",
        SessionType type = SessionType.Live,
        int displayOrder = 1,
        CancellationToken ct = default)
    {
        var session = CreateSession(cohortId, title: title, type: type, displayOrder: displayOrder);
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
        return session;
    }

    public static Recording CreateRecording(
        Guid sessionId,
        string url = "https://storage.example.com/recordings/session-1.mp4",
        string? storageKey = "recordings/session-1.mp4",
        int? durationSeconds = 7200)
    {
        return new Recording
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            Url = url,
            StorageKey = storageKey,
            DurationSeconds = durationSeconds
        };
    }

    public static async Task<Recording> SeedRecordingAsync(
        ElevenDbContext db,
        Guid sessionId,
        string url = "https://storage.example.com/recordings/session-1.mp4",
        int? durationSeconds = 7200,
        CancellationToken ct = default)
    {
        var recording = CreateRecording(sessionId, url: url, durationSeconds: durationSeconds);
        db.Recordings.Add(recording);
        await db.SaveChangesAsync(ct);
        return recording;
    }
}
