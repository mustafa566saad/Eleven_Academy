using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Admissions;
using Eleven.Domain.Admissions;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Eleven.Api.IntegrationTests.Admissions;

public class AdmissionsTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private const string Me = "/api/v1/me/enrollment-requests";
    private const string Admin = "/api/v1/admin/enrollment-requests";
    private const string Promo = "/api/v1/admin/pricing/discounts";
    private readonly List<object> examples = [];
    private static string Key() => Guid.NewGuid().ToString("N");
    private FakeDateTimeProvider Clock => factory.Services.GetRequiredService<FakeDateTimeProvider>();

    private HttpClient Client(Guid id, string role)
    {
        var config = factory.Services.GetRequiredService<IConfiguration>().GetSection("Jwt");
        var token = new JwtSecurityToken(config["Issuer"], config["Audience"],
            [new(ClaimTypes.NameIdentifier, id.ToString()), new(ClaimTypes.Role, role)],
            expires: DateTime.UtcNow.AddHours(1), signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Key"]!)), SecurityAlgorithms.HmacSha256));
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        return http;
    }

    private record Setup(HttpClient Staff, HttpClient Student, HttpClient Other, Guid StudentId, Guid OtherId,
        Guid Course, Guid Cohort, Guid Plan);

    private async Task<Setup> Seed(int capacity = 1, int installments = 1)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var admin = await EnrollmentTestData.SeedStudentUserAsync(db, $"staff-{Key()}@example.test");
        var adminRole = await db.Roles.SingleAsync(x => x.Name == Roles.SuperAdmin);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = adminRole.Id });
        var role = await db.Roles.SingleAsync(x => x.Name == Roles.Student);
        async Task<Guid> Student()
        {
            var u = await EnrollmentTestData.SeedStudentUserAsync(db, $"{Key()}@example.test");
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = u.Id, RoleId = role.Id });
            return u.Id;
        }
        var student = await Student();
        var other = await Student();
        var course = await CatalogTestData.SeedCourseAsync(db, Key());
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, Key(), status: CohortStatus.Open, capacity: capacity);
        var plan = new PricingPlan { CourseId = course.Id, Name = "Test", Price = 1000, InstallmentsCount = installments,
            Type = installments > 1 ? PricingPlanType.Monthly : PricingPlanType.Full };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();
        return new(Client(admin.Id, Roles.SuperAdmin), Client(student, Roles.Student), Client(other, Roles.Student),
            student, other, course.Id, cohort.Id, plan.Id);
    }

    private async Task<JsonNode> Call(HttpClient client, string path, object? body = null, int expected = 200, bool patch = false)
    {
        var method = body == null ? HttpMethod.Get : patch ? HttpMethod.Patch : HttpMethod.Post;
        var response = await client.SendAsync(new HttpRequestMessage(method, path) { Content = body == null ? null : JsonContent.Create(body) });
        var text = await response.Content.ReadAsStringAsync();
        ((int)response.StatusCode).Should().Be(expected, "{0} {1} returned {2}", method, path, text);
        var json = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!;
        lock (examples) examples.Add(new { method = method.Method, path, body, status = expected, response = json });
        return json;
    }

    private void Export(string name)
    {
        if (Environment.GetEnvironmentVariable("ELEVEN_EXPORT") == "1")
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, name + ".json"),
                JsonSerializer.Serialize(examples, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
    }

    private async Task<string> Submit(Setup s, HttpClient client, string? code = null, bool wait = false)
    {
        var codes = code == null ? Array.Empty<string>() : [code];
        var preview = await Call(client, Me + "/preview", new { cohortId = s.Cohort, planId = s.Plan, couponCodes = codes });
        var result = await Call(client, Me, new { cohortId = s.Cohort, planId = s.Plan, couponCodes = codes,
            quoteReference = preview["quoteReference"]!.ToString(), clientRequestId = Key(), joinWaitlistIfFull = wait });
        return result["request"]!["id"]!.ToString();
    }

    private async Task Sweep()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAdmissions>().Sweep(default);
    }

    [Fact]
    public async Task Promotion_lifecycle_ownership_retries_payment_access_and_refund()
    {
        var s = await Seed(installments: 2);
        var staff = s.Staff;
        var student = s.Student;
        var now = Clock.UtcNowOffset;
        var create = new { code = " eleven20 ", name = "20% off the selected course", type = 1, value = 20, scope = 2,
            courseIds = new[] { s.Course }, eligibleStudentIds = new[] { s.StudentId }, startsAt = now, endsAt = now.AddDays(7),
            globalLimit = 1, perStudentLimit = 1, maxDiscountAmount = 300, isActive = true, stacking = 1 };
        var promo = await Call(staff, Promo, create, 201);
        var url = Promo + "/" + promo["id"];
        await Call(staff, Promo, new { code = "ELEVEN20", name = "Collision", type = 1, value = 10 }, 409);
        promo = await Call(staff, url);
        var edit = new { version = promo["version"]!.ToString(), name = "Updated offer" };
        promo = await Call(staff, url, edit, patch: true);
        await Call(staff, url, edit, 409, true);
        foreach (var active in new[] { false, true })
            promo = await Call(staff, url + "/status", new { version = promo["version"]!.ToString(), isActive = active }, patch: true);
        await Call(staff, Promo + "?available=true&search=ELEVEN20");
        await Call(student, $"/api/v1/courses/{s.Course}/available-cohorts");
        await Call(student, $"/api/v1/courses/{s.Course}/pricing-plans");
        var plain = new { cohortId = s.Cohort, planId = s.Plan };
        var priced = new { plain.cohortId, plain.planId, couponCodes = new[] { "ELEVEN20" } };
        await Call(student, Me + "/preview", plain);
        await Call(student, Me + "/preview", priced);
        (await Call(student, Me + "/preview", plain))["total"]!.GetValue<decimal>().Should().Be(1000);
        (await Call(s.Other, Me + "/preview?lang=ar", priced, 400))["title"]!.ToString().Should().Be("Coupon.Ineligible");
        var preview = await Call(student, Me + "/preview", priced);
        preview["total"]!.GetValue<decimal>().Should().Be(800);
        var submit = new { priced.cohortId, priced.planId, priced.couponCodes, quoteReference = preview["quoteReference"]!.ToString(),
            studentNotes = "Morning group", joinWaitlistIfFull = false, clientRequestId = Key() };
        var request = await Call(student, Me, submit);
        var id = request["request"]!["id"]!.ToString();
        (await Call(student, Me, submit)).ToJsonString().Should().Be(request.ToJsonString());
        await Call(student, Me, new { submit.cohortId, submit.planId, submit.couponCodes, submit.quoteReference, clientRequestId = Key() }, 409);
        await Call(s.Other, Me + "/" + id, expected: 404);
        await Call(student, Admin, expected: 403);
        await Call(staff, Admin + "?promoCode=ELEVEN20");
        (await Call(staff, url + "/statistics"))["reserved"]!.GetValue<int>().Should().Be(0);
        var decision = new { clientRequestId = Key(), adminNotes = "Internal" };
        var approval = await Call(staff, Admin + "/" + id + "/approve", decision, patch: true);
        await Call(staff, Admin + "/" + id + "/approve", decision, patch: true);
        (await Call(staff, url + "/statistics"))["reserved"]!.GetValue<int>().Should().Be(1);
        await Call(staff, url + "/status", new { version = promo["version"]!.ToString(), isActive = false }, patch: true);
        (await Call(student, Me + "/" + id)).ToJsonString().Should().NotContain("Internal");
        await Call(student, $"/api/v1/me/cohorts/{s.Cohort}/sessions", expected: 403);
        var pay = Admin + "/" + id + "/payments";
        await Call(staff, pay, new { amount = 100, clientRequestId = Key() });
        var payment = new { amount = 300, clientRequestId = Key() };
        var activated = await Call(staff, pay, payment);
        await Call(staff, pay, payment);
        await Call(staff, pay, new { amount = 301, payment.clientRequestId }, 409);
        var enrollment = activated["detail"]!["seats"]![0]!["enrollmentId"]!.ToString();
        await Call(student, Me + "/" + id);
        await Call(student, $"/api/v1/me/cohorts/{s.Cohort}/sessions");
        await Call(student, $"/api/v1/me/enrollments/{enrollment}/installments");
        await Call(student, "/api/v1/me/notifications");
        await Call(staff, $"/api/v1/admin/enrollments/{enrollment}/payments", new { amount = 400, clientRequestId = Key() }, 201);
        var paymentId = activated["receipts"]![0]!["paymentId"]!.ToString();
        await Call(staff, $"/api/v1/admin/payments/{paymentId}/refund", new { reason = "Test refund" });
        var stats = await Call(staff, url + "/statistics");
        stats["redeemed"]!.GetValue<int>().Should().Be(1);
        stats["refunds"]!.GetValue<decimal>().Should().BeGreaterThan(0);
        (stats["refunds"]!.GetValue<decimal>() + stats["netSales"]!.GetValue<decimal>()).Should().Be(800);
        await Call(staff, url + "/redemptions");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        (await db.Notifications.CountAsync(x => x.UserId == s.StudentId && x.RelatedEntityId == Guid.Parse(id))).Should().Be(3);
        (await db.AuditLogs.AnyAsync(x => x.EntityName == "EnrollmentRequest" && x.EntityId == id)).Should().BeTrue();
        Export("payment");
    }

    [Fact]
    public async Task Expiry_in_fresh_scope_releases_holds_and_preserves_partial_cash_and_fifo()
    {
        var s = await Seed();
        var code = Key();
        var promo = await Call(s.Staff, Promo, new { code, name = "Limited", type = 2, value = 100, globalLimit = 1,
            scope = 5, cohortIds = new[] { s.Cohort } }, 201);
        var id = await Submit(s, s.Student, code);
        var url = Admin + "/" + id;
        await Call(s.Staff, url + "/approve", new { clientRequestId = Key() }, patch: true);
        await Call(s.Staff, url + "/payments", new { amount = 20, clientRequestId = Key() });
        var waiting = await Submit(s, s.Other, wait: true);
        await Call(s.Staff, Admin + "?status=3&sort=fifo");
        var now = Clock.UtcNowOffset;
        try
        {
            Clock.Advance(TimeSpan.FromHours(44));
            await Sweep();
            await Sweep();
            Clock.Advance(TimeSpan.FromHours(5));
            var catalog = await Call(s.Other, $"/api/v1/courses/{s.Course}/available-cohorts");
            catalog["items"]![0]!["availableSeats"]!.GetValue<int>().Should().Be(1);
            await Call(s.Staff, url + "/payments", new { amount = 880, clientRequestId = Key() }, 409);
            await Sweep();
            await Sweep();
            (await Call(s.Staff, url))["detail"]!["returnDue"]!.GetValue<decimal>().Should().Be(20);
            await Call(s.Staff, url + "/cash-return", new { clientRequestId = Key() });
            (await Call(s.Staff, Promo + "/" + promo["id"] + "/statistics"))["remaining"]!.GetValue<int>().Should().Be(1);
            await Call(s.Staff, Admin + "/" + waiting + "/approve", new { clientRequestId = Key() }, patch: true);
            Export("expiry");
        }
        finally { Clock.SetUtcNow(now); }
    }

    [Fact]
    public async Task Changed_terms_require_confirmation_and_trial_requires_no_plan()
    {
        var s = await Seed();
        var id = await Submit(s, s.Student);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await db.PricingPlans.Where(p => p.Id == s.Plan).ExecuteUpdateAsync(p => p.SetProperty(x => x.Price, 1100m));
        await Call(s.Staff, Admin + "/" + id + "/approve", new { clientRequestId = Key() }, 409, true);
        (await Call(s.Student, Me + "/" + id))["request"]!["needsConfirmation"]!.GetValue<bool>().Should().BeTrue();
        var quote = await Call(s.Student, Me + "/preview", new { cohortId = s.Cohort, planId = s.Plan });
        await Call(s.Student, Me + "/" + id + "/reconfirm", new { cohortId = s.Cohort, planId = s.Plan,
            quoteReference = quote["quoteReference"]!.ToString(), clientRequestId = Key() }, patch: true);
        await Call(s.Staff, Admin + "/" + id + "/approve", new { clientRequestId = Key() }, patch: true);
        await Call(s.Student, Me + "/" + id + "/cancel", new { clientRequestId = Key() }, patch: true);
        await Call(s.Staff, Admin + "/" + id + "/approve", new { clientRequestId = Key() }, 409, true);
        await Call(s.Staff, $"/api/v1/admin/cohorts/{s.Cohort}/trial", new { isTrial = true }, patch: true);
        var trial = await Call(s.Student, Me, new { cohortId = s.Cohort, clientRequestId = Key() });
        var result = await Call(s.Staff, Admin + "/" + trial["request"]!["id"] + "/approve", new { clientRequestId = Key() }, patch: true);
        result["detail"]!["request"]!["status"]!.GetValue<int>().Should().Be((int)EnrollmentRequestStatus.Enrolled);
        result["detail"]!["quote"]!["installments"]!.AsArray().Should().BeEmpty();
        Export("reconfirm-trial");
    }

    [Fact]
    public async Task Export_contract_from_Swagger()
    {
        var text = await factory.CreateClient().GetStringAsync("/swagger/v1/swagger.json");
        text.Should().Contain("enrollment-requests");
        if (Environment.GetEnvironmentVariable("ELEVEN_EXPORT") == "1")
            await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi-updated.json"), text);
    }

    [Theory]
    [InlineData(false, 1, 5)]
    [InlineData(false, 5, 1)]
    [InlineData(true, 5, 1)]
    public async Task Final_seat_or_code_is_consumed_once(bool direct, int capacity, int limit)
    {
        var s = await Seed(capacity);
        var code = Key();
        var promo = await Call(s.Staff, Promo, new { code, name = "Single", type = 1, value = 100,
            scope = 2, courseIds = new[] { s.Course }, globalLimit = limit }, 201);
        var first = await Submit(s, s.Student, code);
        var second = direct ? null : await Submit(s, s.Other, code);
        Task<HttpResponseMessage> Approve(string id) => s.Staff.PatchAsJsonAsync(Admin + "/" + id + "/approve",
            new { clientRequestId = Key() });
        var responses = await Task.WhenAll(Approve(first), direct
            ? s.Staff.PostAsJsonAsync("/api/v1/admin/enrollments", new { studentId = s.OtherId, cohortId = s.Cohort,
                planId = s.Plan, couponCodes = new[] { code } }) : Approve(second!));
        responses.Count(x => x.IsSuccessStatusCode).Should().Be(1);
        responses.Single(x => !x.IsSuccessStatusCode).StatusCode.Should().BeOneOf(System.Net.HttpStatusCode.Conflict,
            System.Net.HttpStatusCode.BadRequest);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        (await db.Enrollments.CountAsync(x => x.CohortId == s.Cohort)).Should().Be(1);
        (await db.Cohorts.SingleAsync(x => x.Id == s.Cohort)).EnrolledCount.Should().Be(1);
        var stats = await Call(s.Staff, Promo + "/" + promo["id"] + "/statistics");
        stats["reserved"]!.GetValue<int>().Should().Be(0);
        stats["redeemed"]!.GetValue<int>().Should().Be(1);
    }

    [Fact]
    public async Task Package_checks_all_courses_and_reserves_one_use_and_two_seats()
    {
        var s = await Seed();
        var second = await Seed();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var package = new Package { Slug = Key(), Price = 2000, Courses = [new() { CourseId = s.Course },
            new() { CourseId = second.Course }] };
        db.Packages.Add(package);
        await db.SaveChangesAsync();
        var code = Key();
        var promo = await Call(s.Staff, Promo, new { code, name = "Package", type = 1, value = 20, scope = 4,
            packageIds = new[] { package.Id }, maxDiscountAmount = 300, globalLimit = 1 }, 201);
        var selection = new { cohortId = s.Cohort, planId = s.Plan, packageId = package.Id,
            additionalCohortIds = new[] { second.Cohort }, couponCodes = new[] { code } };
        await Call(s.Student, "/api/v1/packages");
        await Call(s.Student, Me + "/preview", new { selection.cohortId, selection.planId, selection.packageId }, 400);
        var preview = await Call(s.Student, Me + "/preview", selection);
        preview["total"]!.GetValue<decimal>().Should().Be(1700);
        var submitted = await Call(s.Student, Me, new { selection.cohortId, selection.planId, selection.packageId,
            selection.additionalCohortIds, selection.couponCodes, clientRequestId = Key(), quoteReference = preview["quoteReference"]!.ToString() });
        var url = Admin + "/" + submitted["request"]!["id"];
        await Call(s.Staff, url + "/approve", new { clientRequestId = Key() }, patch: true);
        var paid = await Call(s.Staff, url + "/payments", new { amount = 1700, clientRequestId = Key() });
        paid["detail"]!["seats"]!.AsArray().Count.Should().Be(2);
        (await Call(s.Staff, Promo + "/" + promo["id"] + "/statistics"))["redeemed"]!.GetValue<int>().Should().Be(1);
        await Call(s.Student, $"/api/v1/me/cohorts/{second.Cohort}/sessions");
        Export("package");
    }

    [Fact]
    public async Task Upgrade_detects_legacy_collisions_and_preserves_aggregate_usage()
    {
        using var scope = factory.Services.CreateScope();
        var original = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(original.Database.GetConnectionString())
            { InitialCatalog = "Upgrade_" + Key() };
        await using var db = new ElevenDbContext(new DbContextOptionsBuilder<ElevenDbContext>().UseSqlServer(connection.ConnectionString).Options);
        var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        const string previous = "20261125044614_AddAuditLogs";
        await migrator.MigrateAsync(previous);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Discounts (Id,Code,Name,Type,Value,Scope,UsageCount,IsActive,Stacking,CreatedAt,IsDeleted,StackingPolicy)
            VALUES (NEWID(),' OLD','a',1,10,1,5,1,1,SYSDATETIMEOFFSET(),0,1),
                   (NEWID(),'OLD','b',1,10,1,7,1,1,SYSDATETIMEOFFSET(),0,1)
            """);
        var migrate = () => db.Database.MigrateAsync();
        await migrate.Should().ThrowAsync<Microsoft.Data.SqlClient.SqlException>().WithMessage("*IX_Discounts_NormalizedCode*");
        await db.Database.ExecuteSqlRawAsync("UPDATE Discounts SET Code='NEW' WHERE Name='b'");
        await db.Database.MigrateAsync();
        (await db.Discounts.SumAsync(x => x.UsageCount)).Should().Be(12);
        (await db.Discounts.SingleAsync(x => x.Name == "a")).NormalizedCode.Should().Be("OLD");
        await migrator.MigrateAsync(previous);
        await db.Database.MigrateAsync();
        (await db.Discounts.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Full_payment_and_cancellation_release_with_fifo_priority_and_rejection()
    {
        var s = await Seed();
        var code = Key();
        var discount = await Call(s.Staff, Promo, new { code, name = "Single", type = 2, value = 100,
            scope = 5, cohortIds = new[] { s.Cohort }, globalLimit = 1, perStudentLimit = 1 }, 201);
        var first = await Submit(s, s.Student, code);
        var second = await Submit(s, s.Other);
        var url = Admin + "/" + first;
        await Call(s.Staff, url + "/approve", new { clientRequestId = Key() }, patch: true);
        await Call(s.Staff, Admin + "/" + second + "/waitlist", new { clientRequestId = Key() }, patch: true);
        await Call(s.Student, Me + "/" + first + "/cancel", new { clientRequestId = Key() }, patch: true);
        var third = await Submit(s, s.Student, code);
        await Call(s.Staff, Admin + "/" + third + "/waitlist", new { clientRequestId = Key() }, patch: true);
        var later = await Call(s.Staff, Admin + "/" + third);
        later["waitlistPosition"]!.GetValue<int>().Should().Be(2);
        await Call(s.Staff, Admin + "/" + third + "/approve", new { clientRequestId = Key() }, 409, true);
        await Call(s.Staff, Admin + "/" + second + "/reject", new { clientRequestId = Key() }, 400, true);
        await Call(s.Staff, Admin + "/" + second + "/reject", new { clientRequestId = Key(), reason = "Schedule" }, patch: true);
        var approved = Admin + "/" + third;
        await Call(s.Staff, approved + "/approve", new { clientRequestId = Key() }, patch: true);
        var partial = await Call(s.Staff, approved + "/payments", new { amount = 700, clientRequestId = Key() });
        partial["detail"]!["amountDue"]!.GetValue<decimal>().Should().Be(200);
        var paid = await Call(s.Staff, approved + "/payments", new { amount = 200, clientRequestId = Key() });
        paid["detail"]!["amountDue"]!.GetValue<decimal>().Should().Be(0);
        var history = await Call(s.Staff, Promo + "/" + discount["id"] + "/redemptions?status=2");
        history["totalCount"]!.GetValue<int>().Should().Be(1);
        await Call(s.Staff, Admin + "/statistics");
    }

    [Fact]
    public async Task Invalid_selections_and_restricted_audiences_fail_closed()
    {
        var s = await Seed();
        var other = await Seed();
        var code = Key();
        await Call(s.Staff, Promo, new { code, name = "Private", type = 1, value = 20,
            eligibleStudentIds = Array.Empty<Guid>() }, 400);
        await Call(s.Staff, Promo, new { code, name = "Bad scope", type = 1, value = 20, scope = 2,
            cohortIds = new[] { s.Cohort } }, 400);
        await Call(s.Staff, Promo, new { code, name = "Restricted", type = 1, value = 20, scope = 3,
            planIds = new[] { s.Plan }, eligibleStudentIds = new[] { s.StudentId } }, 201);
        await Call(s.Staff, "/api/v1/admin/pricing/calculate", new { planId = s.Plan, couponCodes = new[] { code } }, 400);
        await Call(s.Student, Me + "/preview", new { cohortId = s.Cohort, planId = other.Plan }, 400);
        await Call(s.Student, Me + "/preview", new { cohortId = s.Cohort, planId = s.Plan, couponCodes = new[] { code, code.ToUpperInvariant() } }, 400);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await db.PricingPlans.Where(p => p.Id == s.Plan).ExecuteUpdateAsync(p => p.SetProperty(x => x.IsActive, false));
        await Call(s.Student, Me + "/preview", new { cohortId = s.Cohort, planId = s.Plan }, 400);
        await db.Cohorts.Where(c => c.Id == s.Cohort).ExecuteUpdateAsync(c => c.SetProperty(x => x.Status, CohortStatus.Cancelled));
        await Call(s.Student, Me, new { cohortId = s.Cohort, clientRequestId = Key() }, 400);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Settlement_races_with_cancellation_or_expiry_have_one_outcome(bool atDeadline)
    {
        var s = await Seed();
        var id = await Submit(s, s.Student);
        var url = Admin + "/" + id;
        await Call(s.Staff, url + "/approve", new { clientRequestId = Key() }, patch: true);
        var now = Clock.UtcNowOffset;
        try
        {
            if (atDeadline) Clock.Advance(TimeSpan.FromHours(48));
            var pay = s.Staff.PostAsJsonAsync(url + "/payments", new { amount = 1000, clientRequestId = Key() });
            if (atDeadline)
            {
                await Task.WhenAll(pay, Sweep());
                (await pay).StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
            }
            else
            {
                var cancel = s.Student.PatchAsJsonAsync(Me + "/" + id + "/cancel", new { clientRequestId = Key() });
                (await Task.WhenAll(pay, cancel)).Count(x => x.IsSuccessStatusCode).Should().Be(1);
            }
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var r = await db.EnrollmentRequests.Include(x => x.Receipts).Include(x => x.Seats).SingleAsync(x => x.Id == Guid.Parse(id));
            var settled = r.Status == EnrollmentRequestStatus.Enrolled;
            r.Receipts.Count.Should().Be(settled ? 1 : 0);
            r.Seats.Single().EnrollmentId.HasValue.Should().Be(settled);
            (await db.Cohorts.SingleAsync(x => x.Id == s.Cohort)).EnrolledCount.Should().Be(settled ? 1 : 0);
            if (atDeadline) r.Status.Should().Be(EnrollmentRequestStatus.Expired);
        }
        finally { Clock.SetUtcNow(now); }
    }
}
