using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Submissions.Submit;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Catalog.Materials;
using Eleven.Infrastructure.Catalog.Submissions;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Eleven.Infrastructure.Storage;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class StudentSubmissionsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email, string role, params string[] permissions)
    {
        var jwt = _config.GetSection("Jwt");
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

    private async Task SetEnforcePaymentBlockAsync(bool enabled)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var setting = await db.SiteSettings.FirstOrDefaultAsync(s => s.Key == "EnforcePaymentBlock");
        if (setting is null)
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "EnforcePaymentBlock",
                Value = enabled ? "true" : "false",
                ValueType = "Boolean",
                IsPublic = false,
                Description = "Enforce overdue payment block"
            });
        }
        else
        {
            setting.Value = enabled ? "true" : "false";
        }

        await db.SaveChangesAsync();
    }

    private static async Task<(Cohort Cohort, PricingPlan Plan, Guid InstructorUserId)> SeedCohortPlanAndInstructorAsync(
        ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"sub_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"SUB_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 25);

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var (instructorUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        return (cohort, plan, instructorUser.Id);
    }

    private static MultipartFormDataContent CreateSubmissionForm(
        string? responseText,
        params (string FileName, byte[] Bytes, string ContentType)[] files)
    {
        var form = new MultipartFormDataContent();
        if (responseText is not null)
        {
            form.Add(new StringContent(responseText), "ResponseText");
        }

        foreach (var (fileName, bytes, contentType) in files)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(content, "Files", fileName);
        }

        return form;
    }

    [Fact]
    public async Task Submit_TextOnlyOnTime_AndFileOnlyAtExactDueDate_AreNotLateAndStoreRawText()
    {
        Guid assignmentId;
        ApplicationUser student;
        DateTimeOffset dueDate;
        DateTimeOffset savedClock = DateTimeOffset.UtcNow;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var clock = sp.GetRequiredService<FakeDateTimeProvider>();
            savedClock = clock.UtcNowOffset;

            dueDate = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            var (cohort, plan, _) = await SeedCohortPlanAndInstructorAsync(db);
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            var assignment = await PortalTestData.SeedAssignmentAsync(
                db, cohort.Id, dueDate: dueDate, latePolicy: LatePolicy.Reject, maxAttempts: 3);
            assignmentId = assignment.Id;
        }

        try
        {
            using var scope = _factory.Services.CreateScope();
            var clock = scope.ServiceProvider.GetRequiredService<FakeDateTimeProvider>();

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(student.Id, student.Email!, Roles.Student));

            // 1. Text-only before due date -> raw HTML kept verbatim, IsLate = false
            clock.SetUtcNow(dueDate.AddHours(-1));
            const string rawHtml = "<div>Solution &amp; <script>raw</script></div>";
            using var textForm = CreateSubmissionForm(rawHtml);
            var res1 = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", textForm);
            res1.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto1 = await res1.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
            dto1!.ResponseText.Should().Be(rawHtml);
            dto1.IsLate.Should().BeFalse();
            dto1.AttemptNumber.Should().Be(1);
            dto1.Attachments.Should().BeEmpty();

            // 2. File-only at EXACT due date -> IsLate = false (inclusive)
            clock.SetUtcNow(dueDate);
            var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();
            using var fileForm = CreateSubmissionForm(null, ("exact.pdf", pdfBytes, "application/pdf"));
            var res2 = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", fileForm);
            res2.StatusCode.Should().Be(HttpStatusCode.Created);
            var dto2 = await res2.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
            dto2!.IsLate.Should().BeFalse();
            dto2.AttemptNumber.Should().Be(2);
            dto2.Attachments.Should().ContainSingle(a => a.FileUrl.StartsWith("/api/v1/files/private/submissions/"));
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<FakeDateTimeProvider>().SetUtcNow(savedClock);
        }
    }

    [Fact]
    public async Task Submit_LateBehavior_AcceptAndPenaltyFlagIsLate_RejectGives409AndStoresNoFile()
    {
        var isolatedRoot = Path.Combine(Path.GetTempPath(), $"ElevenSubLate_{Guid.NewGuid():N}");
        Directory.CreateDirectory(isolatedRoot);

        try
        {
            using var customFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["FileStorage:RootPath"] = isolatedRoot
                    });
                });
            });

            var customClient = customFactory.CreateClient();
            Guid acceptId;
            Guid penaltyId;
            Guid rejectId;
            ApplicationUser student;
            DateTimeOffset dueDate = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

            using (var scope = customFactory.Services.CreateScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<ElevenDbContext>();
                sp.GetRequiredService<FakeDateTimeProvider>().SetUtcNow(dueDate.AddMinutes(5));

                var (cohort, plan, _) = await SeedCohortPlanAndInstructorAsync(db);
                (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

                acceptId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: dueDate, latePolicy: LatePolicy.Accept, penaltyPercentPerDay: 0m, maxPenaltyPercent: 0m)).Id;
                penaltyId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: dueDate, latePolicy: LatePolicy.AcceptWithPenalty, penaltyPercentPerDay: 10m, maxPenaltyPercent: 50m)).Id;
                rejectId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: dueDate, latePolicy: LatePolicy.Reject, penaltyPercentPerDay: 0m, maxPenaltyPercent: 0m)).Id;
            }

            customClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(student.Id, student.Email!, Roles.Student));

            // 1. Late with Reject -> 409 Submission.DeadlinePassed and ZERO stored files
            var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();
            using var rejectForm = CreateSubmissionForm("Late attempt", ("late.pdf", pdfBytes, "application/pdf"));
            var rejectRes = await customClient.PostAsync($"/api/v1/me/assignments/{rejectId}/submissions", rejectForm);
            rejectRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await rejectRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Submission.DeadlinePassed");
            Directory.GetFiles(isolatedRoot, "*", SearchOption.AllDirectories).Should().BeEmpty();

            // 2. Late with Accept -> 201, IsLate = true
            using var acceptForm = CreateSubmissionForm("Late accepted");
            var acceptRes = await customClient.PostAsync($"/api/v1/me/assignments/{acceptId}/submissions", acceptForm);
            acceptRes.StatusCode.Should().Be(HttpStatusCode.Created);
            (await acceptRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>())!.IsLate.Should().BeTrue();

            // 3. Late with AcceptWithPenalty -> 201, IsLate = true
            using var penaltyForm = CreateSubmissionForm("Late with penalty");
            var penaltyRes = await customClient.PostAsync($"/api/v1/me/assignments/{penaltyId}/submissions", penaltyForm);
            penaltyRes.StatusCode.Should().Be(HttpStatusCode.Created);
            (await penaltyRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>())!.IsLate.Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(isolatedRoot))
            {
                try { Directory.Delete(isolatedRoot, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public async Task Resubmission_SecondAttemptWorks_LockedAfterGrading409_MaxAttempts409()
    {
        Guid unlimitedId;
        Guid cappedId;
        ApplicationUser student;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var now = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset;

            var (cohort, plan, _) = await SeedCohortPlanAndInstructorAsync(db);
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            unlimitedId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: now.AddDays(5), maxAttempts: null)).Id;
            cappedId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: now.AddDays(5), maxAttempts: 2)).Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(student.Id, student.Email!, Roles.Student));

        // 1. First and second attempt succeed on unlimited assignment
        using var f1 = CreateSubmissionForm("Attempt 1");
        var r1 = await _client.PostAsync($"/api/v1/me/assignments/{unlimitedId}/submissions", f1);
        r1.StatusCode.Should().Be(HttpStatusCode.Created);
        (await r1.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>())!.AttemptNumber.Should().Be(1);

        using var f2 = CreateSubmissionForm("Attempt 2");
        var r2 = await _client.PostAsync($"/api/v1/me/assignments/{unlimitedId}/submissions", f2);
        r2.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto2 = await r2.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        dto2!.AttemptNumber.Should().Be(2);

        // Grade attempt 2 -> locks further resubmission
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var sub2 = await db.Submissions.FirstAsync(s => s.Id == dto2.Id);
            sub2.Status = SubmissionStatus.Graded;
            sub2.Score = 95m;
            sub2.FinalScore = 95m;
            sub2.GradedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        using var f3 = CreateSubmissionForm("Attempt 3 after grading");
        var lockedRes = await _client.PostAsync($"/api/v1/me/assignments/{unlimitedId}/submissions", f3);
        lockedRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await lockedRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Submission.Locked");

        // 2. MaxAttempts = 2 respected
        using var c1 = CreateSubmissionForm("Capped 1");
        (await _client.PostAsync($"/api/v1/me/assignments/{cappedId}/submissions", c1)).StatusCode.Should().Be(HttpStatusCode.Created);

        using var c2 = CreateSubmissionForm("Capped 2");
        (await _client.PostAsync($"/api/v1/me/assignments/{cappedId}/submissions", c2)).StatusCode.Should().Be(HttpStatusCode.Created);

        using var c3 = CreateSubmissionForm("Capped 3");
        var maxRes = await _client.PostAsync($"/api/v1/me/assignments/{cappedId}/submissions", c3);
        maxRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await maxRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Submission.MaxAttemptsReached");
    }

    [Fact]
    public async Task ParallelSubmissions_CreateExactlyOneAttemptAndZeroOrphanFiles()
    {
        var isolatedRoot = Path.Combine(Path.GetTempPath(), $"ElevenSubParallel_{Guid.NewGuid():N}");
        Directory.CreateDirectory(isolatedRoot);

        try
        {
            // Part A: Full HTTP parallel calls with MaxAttempts=1
            using var customFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["FileStorage:RootPath"] = isolatedRoot
                    });
                });
            });

            Guid httpAssignmentId;
            Guid barrierAssignmentId;
            ApplicationUser student;
            DateTimeOffset dueDate;

            using (var scope = customFactory.Services.CreateScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<ElevenDbContext>();
                dueDate = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset.AddDays(5);

                var (cohort, plan, _) = await SeedCohortPlanAndInstructorAsync(db);
                (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

                httpAssignmentId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: dueDate, maxAttempts: 1)).Id;
                barrierAssignmentId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: dueDate, maxAttempts: null)).Id;
            }

            var token = BuildJwt(student.Id, student.Email!, Roles.Student);
            var client1 = customFactory.CreateClient();
            var client2 = customFactory.CreateClient();
            client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();
            using var form1 = CreateSubmissionForm("Parallel 1", ("p1.pdf", pdfBytes, "application/pdf"));
            using var form2 = CreateSubmissionForm("Parallel 2", ("p2.pdf", pdfBytes, "application/pdf"));

            var responses = await Task.WhenAll(
                client1.PostAsync($"/api/v1/me/assignments/{httpAssignmentId}/submissions", form1),
                client2.PostAsync($"/api/v1/me/assignments/{httpAssignmentId}/submissions", form2));

            responses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);

            using (var scope = customFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                (await db.Submissions.CountAsync(s => s.AssignmentId == httpAssignmentId && s.StudentId == student.Id)).Should().Be(1);
            }

            var httpSubFolder = Path.Combine(isolatedRoot, "private", "submissions", httpAssignmentId.ToString());
            Directory.GetFiles(httpSubFolder, "*", SearchOption.AllDirectories).Should().HaveCount(1);

            // Part B: Deterministic unique-index collision via barrier after IUploadService.SaveAsync -> 409 Submission.ConcurrentAttempt & 0 orphans
            var storage = new LocalFileStorage(new FileStorageOptions
            {
                RootPath = isolatedRoot,
                MaxFileSizeBytes = 10 * 1024 * 1024,
                AllowedExtensions = [".pdf"]
            });
            var policyOptions = Options.Create(new UploadPolicyOptions());
            var baseUpload = new UploadService(storage, policyOptions, NullLogger<UploadService>.Instance);
            var barrierUpload = new BarrierUploadService(baseUpload, new Barrier(2));

            async Task<Result<StudentSubmissionDetailDto>> RunBarrierSubmitAsync(string text, string fileName)
            {
                using var scope = customFactory.Services.CreateScope();
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<ElevenDbContext>();
                var svc = new SubmissionService(
                    db,
                    new FixedUserService(student.Id, student.Email!),
                    sp.GetRequiredService<IEnrollmentAccessService>(),
                    barrierUpload,
                    policyOptions,
                    sp.GetRequiredService<IDateTimeProvider>(),
                    NullLogger<SubmissionService>.Instance);

                await using var ms = new MemoryStream(pdfBytes);
                return await svc.SubmitAsync(
                    barrierAssignmentId,
                    new SubmitSubmissionRequest(text, [new SubmissionUploadFile(ms, fileName)]));
            }

            var raceResults = await Task.WhenAll(
                RunBarrierSubmitAsync("Race A", "raceA.pdf"),
                RunBarrierSubmitAsync("Race B", "raceB.pdf"));

            raceResults.Count(r => r.IsSuccess).Should().Be(1);
            var failedRace = raceResults.Single(r => r.IsFailure);
            failedRace.Error.Code.Should().Be("Submission.ConcurrentAttempt");
            failedRace.Error.Type.Should().Be(ErrorType.Conflict);

            var raceSubFolder = Path.Combine(isolatedRoot, "private", "submissions", barrierAssignmentId.ToString());
            Directory.GetFiles(raceSubFolder, "*", SearchOption.AllDirectories).Should().HaveCount(1);
        }
        finally
        {
            if (Directory.Exists(isolatedRoot))
            {
                try { Directory.Delete(isolatedRoot, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public async Task Validation_Empty_TooLong_TooManyFiles_Oversize_DisallowedType_Return400WithNothingStored()
    {
        var isolatedRoot = Path.Combine(Path.GetTempPath(), $"ElevenSubVal_{Guid.NewGuid():N}");
        Directory.CreateDirectory(isolatedRoot);

        try
        {
            using var customFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Uploads:SubmissionAttachments:MaxBytes"] = "512",
                        ["Uploads:SubmissionAttachments:MaxFiles"] = "2",
                        ["FileStorage:RootPath"] = isolatedRoot
                    });
                });
            });

            var customClient = customFactory.CreateClient();
            Guid assignmentId;
            ApplicationUser student;

            using (var scope = customFactory.Services.CreateScope())
            {
                var sp = scope.ServiceProvider;
                var db = sp.GetRequiredService<ElevenDbContext>();
                var now = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset;

                var (cohort, plan, _) = await SeedCohortPlanAndInstructorAsync(db);
                (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
                assignmentId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: now.AddDays(5))).Id;
            }

            customClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(student.Id, student.Email!, Roles.Student));

            var smallPdf = "%PDF-1.7\n%%EOF"u8.ToArray();

            // 1. Neither responseText nor files -> 400
            using var emptyForm = CreateSubmissionForm("   ");
            (await customClient.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", emptyForm))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 2. ResponseText > 10000 -> 400
            using var longForm = CreateSubmissionForm(new string('x', 10001));
            (await customClient.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", longForm))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 3. Too many files (3 > MaxFiles 2) -> 400
            using var tooManyForm = CreateSubmissionForm(
                null,
                ("a.pdf", smallPdf, "application/pdf"),
                ("b.pdf", smallPdf, "application/pdf"),
                ("c.pdf", smallPdf, "application/pdf"));
            (await customClient.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", tooManyForm))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 4. First valid file + second disallowed extension -> 400 & first file rolled back
            using var badTypeForm = CreateSubmissionForm(
                null,
                ("good.pdf", smallPdf, "application/pdf"),
                ("bad.exe", [0x4D, 0x5A], "application/octet-stream"));
            (await customClient.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", badTypeForm))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 5. Oversize (> 512 bytes) -> 400
            var bigPdf = new byte[1024];
            "%PDF-1.7\n"u8.CopyTo(bigPdf);
            using var oversizeForm = CreateSubmissionForm(null, ("big.pdf", bigPdf, "application/pdf"));
            (await customClient.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", oversizeForm))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            using (var scope = customFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                (await db.Submissions.IgnoreQueryFilters().CountAsync(s => s.AssignmentId == assignmentId)).Should().Be(0);
            }

            Directory.GetFiles(isolatedRoot, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(isolatedRoot))
            {
                try { Directory.Delete(isolatedRoot, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public async Task AccessAndFileRule_EnforcesCohortAccess_AndOwnerVsOtherStudentVsInstructor()
    {
        Guid assignmentId;
        Guid instructorUserId;
        ApplicationUser studentA;
        ApplicationUser studentB;
        ApplicationUser outsider;
        ApplicationUser overdueStudent;
        byte[] pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan, instId) = await SeedCohortPlanAndInstructorAsync(db);
            instructorUserId = instId;
            assignmentId = (await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: fakeClock.UtcNowOffset.AddDays(5))).Id;

            (studentA, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (studentB, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            outsider = await EnrollmentTestData.SeedStudentUserAsync(db, $"out_{Guid.NewGuid():N}@eleven.academy");

            overdueStudent = await EnrollmentTestData.SeedStudentUserAsync(db, $"ov_{Guid.NewGuid():N}@eleven.academy");
            var stuRole = await db.Roles.FirstAsync(r => r.Name == Roles.Student);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = overdueStudent.Id, RoleId = stuRole.Id });
            await db.SaveChangesAsync();

            var ovEnroll = await EnrollmentTestData.SeedEnrollmentAsync(db, overdueStudent.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
            await EnrollmentTestData.SeedInstallmentAsync(
                db, ovEnroll.Id, sequence: 1,
                dueDate: DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(-10),
                amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);
        }

        // 1. Not enrolled -> 403 Access.NotEnrolled
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(outsider.Id, outsider.Email!, Roles.Student));
        using var outForm = CreateSubmissionForm("Not enrolled");
        var outRes = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", outForm);
        outRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await outRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotEnrolled");

        // 2. Overdue with EnforcePaymentBlock OFF (C2) -> 201 + 200 on attachment download
        await SetEnforcePaymentBlockAsync(false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(overdueStudent.Id, overdueStudent.Email!, Roles.Student));
        using var ovOffForm = CreateSubmissionForm("Overdue C2", ("ov.pdf", pdfBytes, "application/pdf"));
        var ovOffRes = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", ovOffForm);
        ovOffRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var ovDto = await ovOffRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        (await _client.GetAsync(ovDto!.Attachments[0].FileUrl)).StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Overdue with EnforcePaymentBlock ON -> 403 Access.PaymentOverdue on submit AND download
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            using var ovOnForm = CreateSubmissionForm("Blocked overdue");
            var ovOnRes = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", ovOnForm);
            ovOnRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ovOnRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.PaymentOverdue");

            (await _client.GetAsync(ovDto.Attachments[0].FileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }

        // 4. Student A submits with attachment
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(studentA.Id, studentA.Email!, Roles.Student));
        using var aForm = CreateSubmissionForm("Student A solution", ("solA.pdf", pdfBytes, "application/pdf"));
        var aRes = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", aForm);
        aRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var aDto = await aRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        var aFileUrl = aDto!.Attachments[0].FileUrl;

        // Student A can download -> 200
        var aFileRes = await _client.GetAsync(aFileUrl);
        aFileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await aFileRes.Content.ReadAsByteArrayAsync()).Should().Equal(pdfBytes);

        // Student B (same cohort!) gets 403 on Student A's attachment
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(studentB.Id, studentB.Email!, Roles.Student));
        (await _client.GetAsync(aFileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Cohort's instructor (without files.read.any) gets 200
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));
        var instFileRes = await _client.GetAsync(aFileUrl);
        instFileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await instFileRes.Content.ReadAsByteArrayAsync()).Should().Equal(pdfBytes);
    }

    private sealed class BarrierUploadService(IUploadService inner, Barrier barrier) : IUploadService
    {
        public async Task<Result<StoredFile>> SaveAsync(
            UploadCategory category,
            string folder,
            Stream stream,
            string fileName,
            CancellationToken ct = default)
        {
            var result = await inner.SaveAsync(category, folder, stream, fileName, ct);
            barrier.SignalAndWait(TimeSpan.FromSeconds(10));
            return result;
        }

        public Task DeleteAsync(IEnumerable<string> keys, CancellationToken ct = default) =>
            inner.DeleteAsync(keys, ct);
    }

    private sealed class FixedUserService(Guid userId, string email) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => email;
        public bool IsAuthenticated => true;
        public IReadOnlyList<string> Roles => [Domain.Constants.Roles.Student];
        public IReadOnlyList<string> Permissions => [];
        public bool HasPermission(string permission) => false;
    }
}
