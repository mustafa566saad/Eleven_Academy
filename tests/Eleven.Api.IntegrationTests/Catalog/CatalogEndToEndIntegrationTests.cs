using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Instructors.DTOs;
using Eleven.Application.Recordings.DTOs;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Catalog;

public class CatalogEndToEndIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private static readonly byte[] ValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    ];

    private string GenerateAdminJwt()
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin),
            new("permission", Permissions.InstructorsRead),
            new("permission", Permissions.InstructorsWrite),
            new("permission", Permissions.InstructorsDelete),
            new("permission", Permissions.CoursesRead),
            new("permission", Permissions.CoursesWrite),
            new("permission", Permissions.CoursesDelete),
            new("permission", Permissions.CohortsRead),
            new("permission", Permissions.CohortsWrite),
            new("permission", Permissions.CohortsDelete),
            new("permission", Permissions.SessionsRead),
            new("permission", Permissions.SessionsWrite),
            new("permission", Permissions.SessionsDelete)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task Catalog_EndToEnd_Lifecycle_Succeeds()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. Create Instructor
        var createInstructorReq = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 1,
            IsActive: true,
            Translations:
            [
                new InstructorTranslationDto("ar", "د. أحمد خليل", "مدرب معتمد في هندسة البرمجيات", "هندسة برمجيات"),
                new InstructorTranslationDto("en", "Dr. Ahmed Khalil", "Certified software engineering instructor", "Software Engineering")
            ]);

        var instructorRes = await _client.PostAsJsonAsync("/api/v1/admin/instructors", createInstructorReq);
        instructorRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var instructor = await instructorRes.Content.ReadFromJsonAsync<AdminInstructorDto>();
        instructor.Should().NotBeNull();
        instructor!.Id.Should().NotBeEmpty();

        // 2. Create Course
        var courseSlug = $"full-stack-bootcamp-{Guid.NewGuid():N}";
        var createCourseReq = new CreateCourseRequest(
            Slug: courseSlug,
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("ar", "معسكر تطوير الويب المتكامل", "تعلم تطوير الويب من الصفر حتى الاحتراف", "موجز المعسكر", "بناء تطبيقات كاملة"),
                new CourseTranslationDto("en", "Full Stack Web Bootcamp", "Learn web development from scratch to production", "Bootcamp overview", "Build full applications")
            ]);

        var courseRes = await _client.PostAsJsonAsync("/api/v1/admin/courses", createCourseReq);
        courseRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var course = await courseRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        course.Should().NotBeNull();
        course!.Id.Should().NotBeEmpty();

        // 3. Assign Instructor to Course
        var assignInstructorsReq = new[] { instructor.Id };
        var assignRes = await _client.PutAsJsonAsync($"/api/v1/admin/courses/{course.Id}/instructors", assignInstructorsReq);
        assignRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedCourseInstructors = await assignRes.Content.ReadFromJsonAsync<List<CourseInstructorDto>>();
        updatedCourseInstructors.Should().NotBeNull();
        updatedCourseInstructors!.Should().ContainSingle(i => i.InstructorId == instructor.Id);

        // 4. Upload Course Thumbnail
        using var formData = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidPngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formData.Add(fileContent, "File", "thumbnail.png");

        var thumbnailRes = await _client.PostAsync($"/api/v1/admin/courses/{course.Id}/thumbnail", formData);
        thumbnailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var courseWithThumbnail = await thumbnailRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        courseWithThumbnail.Should().NotBeNull();
        courseWithThumbnail!.ThumbnailUrl.Should().NotBeNullOrWhiteSpace();

        // 5. Public Course Catalog Browsing (Anonymous, Arabic & English)
        _client.DefaultRequestHeaders.Authorization = null;

        // 5a. Public list in Arabic
        var publicListArRes = await _client.GetAsync($"/api/v1/courses?slug={courseSlug}&lang=ar");
        publicListArRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedListAr = await publicListArRes.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pagedListAr.Should().NotBeNull();
        var courseAr = pagedListAr!.Items.FirstOrDefault(c => c.Id == course.Id);
        courseAr.Should().NotBeNull();
        courseAr!.Title.Should().Be("معسكر تطوير الويب المتكامل");

        // 5b. Public list in English
        var publicListEnRes = await _client.GetAsync($"/api/v1/courses?slug={courseSlug}&lang=en");
        publicListEnRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedListEn = await publicListEnRes.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pagedListEn.Should().NotBeNull();
        var courseEn = pagedListEn!.Items.FirstOrDefault(c => c.Id == course.Id);
        courseEn.Should().NotBeNull();
        courseEn!.Title.Should().Be("Full Stack Web Bootcamp");

        // 5c. Public detail in Arabic
        var publicDetailArRes = await _client.GetAsync($"/api/v1/courses/{course.Id}?lang=ar");
        publicDetailArRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailAr = await publicDetailArRes.Content.ReadFromJsonAsync<CourseDetailDto>();
        detailAr.Should().NotBeNull();
        detailAr!.Title.Should().Be("معسكر تطوير الويب المتكامل");
        detailAr.ThumbnailUrl.Should().NotBeNullOrWhiteSpace();
        detailAr.Instructors.Should().ContainSingle(i => i.InstructorId == instructor.Id);

        // 5d. Public detail in English
        var publicDetailEnRes = await _client.GetAsync($"/api/v1/courses/{course.Id}?lang=en");
        publicDetailEnRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailEn = await publicDetailEnRes.Content.ReadFromJsonAsync<CourseDetailDto>();
        detailEn.Should().NotBeNull();
        detailEn!.Title.Should().Be("Full Stack Web Bootcamp");
        detailEn.Instructors.Should().ContainSingle(i => i.InstructorId == instructor.Id);

        // 6. Create Cohort with Capacity = 2 (Requires Admin)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
        var createCohortReq = new CreateCohortRequest(
            CourseId: course.Id,
            Code: $"COH-{Guid.NewGuid():N}"[..12],
            StartDate: today,
            EndDate: today.AddMonths(3),
            Capacity: 2,
            Status: CohortStatus.Open,
            Location: "Online Live",
            Notes: "Winter 2026 Batch");

        var cohortRes = await _client.PostAsJsonAsync("/api/v1/admin/cohorts", createCohortReq);
        cohortRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var cohort = await cohortRes.Content.ReadFromJsonAsync<CohortDto>();
        cohort.Should().NotBeNull();
        cohort!.Capacity.Should().Be(2);
        cohort.EnrolledCount.Should().Be(0);
        cohort.AvailableSeats.Should().Be(2);

        // 7. Atomic Seat Reservation via ICohortSeatService
        using (var scope = factory.Services.CreateScope())
        {
            var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

            // First reservation: OK (Enrolled: 0 -> 1)
            var reserve1 = await seatService.ReserveSeatAsync(cohort.Id);
            reserve1.IsSuccess.Should().BeTrue();

            // Second reservation: OK (Enrolled: 1 -> 2, full capacity)
            var reserve2 = await seatService.ReserveSeatAsync(cohort.Id);
            reserve2.IsSuccess.Should().BeTrue();

            // Third reservation: Fails with Cohort.AtCapacity
            var reserve3 = await seatService.ReserveSeatAsync(cohort.Id);
            reserve3.IsSuccess.Should().BeFalse();
            reserve3.Error.Code.Should().Be("Cohort.AtCapacity");
        }

        // Verify cohort seats via API
        var cohortGetRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohort.Id}");
        cohortGetRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var cohortAfterReservation = await cohortGetRes.Content.ReadFromJsonAsync<CohortDto>();
        cohortAfterReservation.Should().NotBeNull();
        cohortAfterReservation!.EnrolledCount.Should().Be(2);
        cohortAfterReservation.AvailableSeats.Should().Be(0);

        // 8. Create Live Session
        var sessionStart = DateTimeOffset.UtcNow.AddDays(8);
        var sessionEnd = sessionStart.AddHours(2);
        var createSessionReq = new CreateSessionRequest(
            Title: "Session 1: Introduction to Architecture",
            Description: "Live session walking through system architecture and modular monoliths.",
            Type: SessionType.Live,
            StartsAt: sessionStart,
            EndsAt: sessionEnd,
            MeetingLink: "https://meet.google.com/abc-defg-hij",
            Room: null,
            DisplayOrder: 1);

        var sessionRes = await _client.PostAsJsonAsync($"/api/v1/admin/cohorts/{cohort.Id}/sessions", createSessionReq);
        sessionRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var session = await sessionRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        session.Should().NotBeNull();
        session!.Type.Should().Be(SessionType.Live);
        session.MeetingLink.Should().Be("https://meet.google.com/abc-defg-hij");

        // 9. Create Recording for the Session
        var createRecordingReq = new CreateRecordingRequest(
            Url: "https://storage.example.com/recordings/winter2026-session1.mp4",
            StorageKey: null,
            DurationSeconds: 7200);

        var recordingRes = await _client.PostAsJsonAsync($"/api/v1/admin/sessions/{session.Id}/recordings", createRecordingReq);
        recordingRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var recording = await recordingRes.Content.ReadFromJsonAsync<AdminRecordingDto>();
        recording.Should().NotBeNull();
        recording!.SessionId.Should().Be(session.Id);
        recording.Url.Should().Be(createRecordingReq.Url);
        recording.DurationSeconds.Should().Be(7200);
    }
}
