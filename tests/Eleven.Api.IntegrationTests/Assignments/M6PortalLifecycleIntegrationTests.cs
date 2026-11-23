using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Materials.DTOs;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

/// <summary>
/// M6-T13 — Close M6: full portal lifecycle E2E with fake clock (including resubmission before grading
/// and EnforcePaymentBlock ON), DoD checks, constant query counts on list endpoints, and clean-DB idempotency.
/// </summary>
[Collection("IntegrationTests")]
public class M6PortalLifecycleIntegrationTests(CustomWebApplicationFactory factory)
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
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"m6e2e_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"M6E_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 30);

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

        var (instUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        return (cohort, plan, instUser.Id);
    }

    [Fact]
    public async Task LifecycleE2E_MaterialAssignmentResubmissionLateGradeIsolationAndOverdueBlock()
    {
        var clock = _factory.Services.GetRequiredService<FakeDateTimeProvider>();
        var savedClock = clock.UtcNowOffset;

        Guid cohortId;
        Guid instructorUserId;
        ApplicationUser studentA;
        ApplicationUser studentB;
        ApplicationUser outsider;
        Guid enrollmentAId;

        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var dueDate = t0.AddDays(2); // 2026-12-03 10:00 UTC

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            clock.SetUtcNow(t0);

            var (cohort, plan, instId) = await SeedCohortPlanAndInstructorAsync(db);
            cohortId = cohort.Id;
            instructorUserId = instId;

            (studentA, var enrollmentA) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            enrollmentAId = enrollmentA.Id;
            (studentB, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            outsider = await EnrollmentTestData.SeedStudentUserAsync(db, $"outsider_{Guid.NewGuid():N}@eleven.academy");
        }

        var pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();

        try
        {
            // 1. Instructor uploads a material & creates an assignment with late penalty (10%/day, max 30%) + 1 attachment
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor,
                    Permissions.MaterialsManage, Permissions.AssignmentsManage, Permissions.SubmissionsGrade));

            using var matForm = new MultipartFormDataContent();
            matForm.Add(new StringContent("Lecture 1 Deck"), "Title");
            matForm.Add(new StringContent("Core concepts"), "Description");
            matForm.Add(new StringContent(((int)MaterialType.Presentation).ToString()), "Type");
            var matFile = new ByteArrayContent(pdfBytes);
            matFile.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            matForm.Add(matFile, "File", "lecture1.pdf");

            var matRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", matForm);
            matRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var materialDto = await matRes.Content.ReadFromJsonAsync<MaterialDto>();
            var materialUrl = materialDto!.FileUrl;

            var asgRes = await _client.PostAsJsonAsync(
                $"/api/v1/instructor/cohorts/{cohortId}/assignments",
                new CreateAssignmentRequest(
                    "Project 1",
                    "Implement module",
                    dueDate,
                    MaxScore: 100m,
                    LatePolicy: LatePolicy.AcceptWithPenalty,
                    PenaltyPercentPerDay: 10m,
                    MaxPenaltyPercent: 30m,
                    MaxAttempts: 3));
            asgRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var assignmentDto = await asgRes.Content.ReadFromJsonAsync<AssignmentDetailDto>();
            var assignmentId = assignmentDto!.Id;

            using var attForm = new MultipartFormDataContent();
            var attFile = new ByteArrayContent(pdfBytes);
            attFile.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            attForm.Add(attFile, "File", "spec.pdf");

            var attRes = await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", attForm);
            attRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var attachmentDto = await attRes.Content.ReadFromJsonAsync<AssignmentAttachmentDto>();
            var assignmentAttachmentUrl = attachmentDto!.FileUrl;

            // 2. DoD check: non-enrolled student cannot access cohort materials (403)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(outsider.Id, outsider.Email!, Roles.Student));
            var outsiderMatList = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
            outsiderMatList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await outsiderMatList.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotEnrolled");
            (await _client.GetAsync(materialUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 3. Enrolled paid Student A lists materials & assignments and downloads both files
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(studentA.Id, studentA.Email!, Roles.Student));

            var stuMatList = await _client.GetFromJsonAsync<PagedResult<StudentMaterialDto>>($"/api/v1/me/cohorts/{cohortId}/materials");
            stuMatList!.Items.Should().ContainSingle(m => m.Id == materialDto.Id);

            var stuAsgList = await _client.GetFromJsonAsync<PagedResult<StudentAssignmentDto>>($"/api/v1/me/cohorts/{cohortId}/assignments");
            stuAsgList!.Items.Should().ContainSingle(a => a.Id == assignmentId);

            var dlMat = await _client.GetAsync(materialUrl);
            dlMat.StatusCode.Should().Be(HttpStatusCode.OK);
            (await dlMat.Content.ReadAsByteArrayAsync()).Should().Equal(pdfBytes);

            var dlAtt = await _client.GetAsync(assignmentAttachmentUrl);
            dlAtt.StatusCode.Should().Be(HttpStatusCode.OK);
            (await dlAtt.Content.ReadAsByteArrayAsync()).Should().Equal(pdfBytes);

            // 4. Student A submits Attempt 1 on time, then resubmits Attempt 2 late (+36h = 2 days late) with a file
            clock.SetUtcNow(dueDate.AddHours(-2));
            using var sub1Form = new MultipartFormDataContent();
            sub1Form.Add(new StringContent("Initial draft attempt"), "ResponseText");
            var sub1Res = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", sub1Form);
            sub1Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var sub1 = await sub1Res.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
            sub1!.AttemptNumber.Should().Be(1);
            sub1.IsLate.Should().BeFalse();

            // Advance fake clock 1.5 days past DueDate -> ceil(1.5) = 2 days late -> 20% penalty
            clock.SetUtcNow(dueDate.AddHours(36));
            using var sub2Form = new MultipartFormDataContent();
            sub2Form.Add(new StringContent("Final resubmission"), "ResponseText");
            var sub2File = new ByteArrayContent(pdfBytes);
            sub2File.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            sub2Form.Add(sub2File, "Files", "solution.pdf");

            var sub2Res = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", sub2Form);
            sub2Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var sub2 = await sub2Res.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
            sub2!.AttemptNumber.Should().Be(2);
            sub2.IsLate.Should().BeTrue();
            var submissionFileUrl = sub2.Attachments.Single().FileUrl;

            // 5. Instructor lists submissions (sees latest Attempt 2), views detail (sees Attempt 1 in EarlierAttempts), grades Attempt 2 (raw 80 -> 20% penalty -> 64.00)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));

            var instSubList = await _client.GetFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>(
                $"/api/v1/instructor/assignments/{assignmentId}/submissions");
            instSubList!.Items.Should().ContainSingle(s => s.Id == sub2.Id && s.AttemptNumber == 2);

            var instSubDetail = await _client.GetFromJsonAsync<InstructorSubmissionDetailDto>(
                $"/api/v1/instructor/submissions/{sub2.Id}");
            instSubDetail!.EarlierAttempts.Should().ContainSingle(e => e.Id == sub1.Id && e.AttemptNumber == 1);

            var gradeRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/submissions/{sub2.Id}/grade",
                new GradeSubmissionRequest(80m, "Good resubmission, 2 days late penalty applied."));
            gradeRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var graded = await gradeRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
            graded!.Score.Should().Be(80m);
            graded.PenaltyPercent.Should().Be(20m);
            graded.FinalScore.Should().Be(64.00m);

            // 6. Student A sees final score with penalty and assignment is locked for resubmission
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(studentA.Id, studentA.Email!, Roles.Student));

            var stuSubView = await _client.GetFromJsonAsync<StudentSubmissionDetailDto>($"/api/v1/me/submissions/{sub2.Id}");
            stuSubView!.Status.Should().Be(SubmissionStatus.Graded);
            stuSubView.Score.Should().Be(80m);
            stuSubView.PenaltyPercent.Should().Be(20m);
            stuSubView.FinalScore.Should().Be(64.00m);
            stuSubView.Feedback.Should().Contain("2 days late");

            var stuAsgAfterGrade = await _client.GetFromJsonAsync<PagedResult<StudentAssignmentDto>>(
                $"/api/v1/me/cohorts/{cohortId}/assignments");
            stuAsgAfterGrade!.Items.Single().MySubmission!.CanResubmit.Should().BeFalse();
            stuAsgAfterGrade.Items.Single().MySubmission!.FinalScore.Should().Be(64.00m);

            // 7. Student B (enrolled in same cohort) cannot download Student A's submission file (403)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(studentB.Id, studentB.Email!, Roles.Student));
            (await _client.GetAsync(submissionFileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 8. Overdue payment past grace with EnforcePaymentBlock ON blocks Student A on EVERY student endpoint
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                await EnrollmentTestData.SeedInstallmentAsync(
                    db,
                    enrollmentAId,
                    sequence: 2,
                    dueDate: DateOnly.FromDateTime(clock.UtcNow).AddDays(-10),
                    amount: 500m,
                    paidAmount: 0m,
                    status: InstallmentStatus.Pending);
            }

            await SetEnforcePaymentBlockAsync(true);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(studentA.Id, studentA.Email!, Roles.Student));

            (await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync($"/api/v1/me/submissions/{sub2.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync(materialUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync(assignmentAttachmentUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.GetAsync(submissionFileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            using var blockedSubForm = new MultipartFormDataContent();
            blockedSubForm.Add(new StringContent("Blocked"), "ResponseText");
            var blockedPost = await _client.PostAsync($"/api/v1/me/assignments/{assignmentId}/submissions", blockedSubForm);
            blockedPost.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await blockedPost.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.PaymentOverdue");
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
            clock.SetUtcNow(savedClock);
        }
    }

    [Fact]
    public async Task ListEndpoints_QueryCountsStayConstantBetween1And5Items()
    {
        Guid cohort1Id, cohort5Id;
        Guid inst1Id, inst5Id;
        ApplicationUser student1, student5;
        Guid asg1Id, asg5Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

            var (c1, p1, i1) = await SeedCohortPlanAndInstructorAsync(db);
            cohort1Id = c1.Id;
            inst1Id = i1;
            (student1, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, c1.Id, p1.Id);
            await PortalTestData.SeedMaterialAsync(db, c1.Id, title: "M1");
            var a1 = await PortalTestData.SeedAssignmentAsync(db, c1.Id, title: "A1");
            asg1Id = a1.Id;
            await PortalTestData.SeedSubmissionAsync(db, a1.Id, student1.Id);

            var (c5, p5, i5) = await SeedCohortPlanAndInstructorAsync(db);
            cohort5Id = c5.Id;
            inst5Id = i5;
            (student5, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, c5.Id, p5.Id);
            var a5Main = await PortalTestData.SeedAssignmentAsync(db, c5.Id, title: "A5-Main");
            asg5Id = a5Main.Id;
            await PortalTestData.SeedSubmissionAsync(db, a5Main.Id, student5.Id);

            for (var i = 1; i <= 5; i++)
            {
                await PortalTestData.SeedMaterialAsync(db, c5.Id, title: $"M{i}", displayOrder: i);
                if (i > 1)
                {
                    await PortalTestData.SeedAssignmentAsync(db, c5.Id, title: $"A{i}");
                }

                var (extraStu, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, c5.Id, p5.Id);
                await PortalTestData.SeedSubmissionAsync(db, a5Main.Id, extraStu.Id);
            }
        }

        // Warm up caches for all 4 tokens
        var inst1Token = BuildJwt(inst1Id, "i1@eleven.academy", Roles.Instructor, Permissions.MaterialsManage, Permissions.AssignmentsManage, Permissions.SubmissionsGrade);
        var inst5Token = BuildJwt(inst5Id, "i5@eleven.academy", Roles.Instructor, Permissions.MaterialsManage, Permissions.AssignmentsManage, Permissions.SubmissionsGrade);
        var stu1Token = BuildJwt(student1.Id, student1.Email!, Roles.Student);
        var stu5Token = BuildJwt(student5.Id, student5.Email!, Roles.Student);

        async Task<int> MeasureAsync(string token, string url)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            // Warm up once
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);

            var counter = new EfSqlCommandCounter();
            using var sub = DiagnosticListener.AllListeners.Subscribe(counter);
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            return counter.Count;
        }

        // 1. Instructor materials list
        (await MeasureAsync(inst5Token, $"/api/v1/instructor/cohorts/{cohort5Id}/materials"))
            .Should().Be(await MeasureAsync(inst1Token, $"/api/v1/instructor/cohorts/{cohort1Id}/materials"));

        // 2. Student materials list
        (await MeasureAsync(stu5Token, $"/api/v1/me/cohorts/{cohort5Id}/materials"))
            .Should().Be(await MeasureAsync(stu1Token, $"/api/v1/me/cohorts/{cohort1Id}/materials"));

        // 3. Instructor assignments list
        (await MeasureAsync(inst5Token, $"/api/v1/instructor/cohorts/{cohort5Id}/assignments"))
            .Should().Be(await MeasureAsync(inst1Token, $"/api/v1/instructor/cohorts/{cohort1Id}/assignments"));

        // 4. Student assignments list
        (await MeasureAsync(stu5Token, $"/api/v1/me/cohorts/{cohort5Id}/assignments"))
            .Should().Be(await MeasureAsync(stu1Token, $"/api/v1/me/cohorts/{cohort1Id}/assignments"));

        // 5. Instructor submissions list
        (await MeasureAsync(inst5Token, $"/api/v1/instructor/assignments/{asg5Id}/submissions"))
            .Should().Be(await MeasureAsync(inst1Token, $"/api/v1/instructor/assignments/{asg1Id}/submissions"));
    }

    [Fact]
    public async Task CleanDb_MigrationsApplyAndDoubleSeedingIsIdempotent()
    {
        var baseConn = _config.GetConnectionString("Default")!;
        var builder = new SqlConnectionStringBuilder(baseConn)
        {
            InitialCatalog = $"ElevenAcademy_M6Clean_{Guid.NewGuid():N}"
        };
        var cleanConn = builder.ConnectionString;

        try
        {
            using var cleanFactory = _factory.WithWebHostBuilder(web =>
            {
                web.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = cleanConn
                    });
                });
            });

            // Trigger host startup (which runs MigrateAsync + DbSeeder.SeedAsync once)
            using var client = cleanFactory.CreateClient();
            (await client.GetAsync("/health")).StatusCode.Should().Be(HttpStatusCode.OK);

            // Run DbSeeder.SeedAsync a second time explicitly
            using var scope = cleanFactory.Services.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            await DbSeeder.SeedAsync(sp);

            var adminRole = await db.Roles.FirstAsync(r => r.Name == Roles.Admin);
            var instructorRole = await db.Roles.FirstAsync(r => r.Name == Roles.Instructor);

            var m6Codes = new[]
            {
                Permissions.MaterialsManage,
                Permissions.AssignmentsManage,
                Permissions.SubmissionsGrade,
                Permissions.CohortsAccessAny
            };

            foreach (var code in m6Codes)
            {
                var perm = await db.Permissions.SingleAsync(p => p.Code == code);
                var adminGrantCount = await db.RolePermissions.CountAsync(
                    rp => rp.RoleId == adminRole.Id && rp.PermissionId == perm.Id);
                adminGrantCount.Should().Be(1, because: $"Admin should have '{code}' granted exactly once");

                var expectedInstCount = code == Permissions.CohortsAccessAny ? 0 : 1;
                var instGrantCount = await db.RolePermissions.CountAsync(
                    rp => rp.RoleId == instructorRole.Id && rp.PermissionId == perm.Id);
                instGrantCount.Should().Be(expectedInstCount, because: $"Instructor grant count for '{code}'");
            }
        }
        finally
        {
            var masterBuilder = new SqlConnectionStringBuilder(baseConn) { InitialCatalog = "master" };
            await using var conn = new SqlConnection(masterBuilder.ConnectionString);
            await conn.OpenAsync();
            var dropSql = $@"
                IF DB_ID(N'{builder.InitialCatalog}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{builder.InitialCatalog}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{builder.InitialCatalog}];
                END";
            await using var cmd = new SqlCommand(dropSql, conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private sealed class EfSqlCommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private int _count;
        public int Count => _count;

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == DbLoggerCategory.Name)
            {
                value.Subscribe(this);
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == RelationalEventId.CommandExecuting.Name)
            {
                Interlocked.Increment(ref _count);
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }
}
