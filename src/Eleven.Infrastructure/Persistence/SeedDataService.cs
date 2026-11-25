using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Persistence;

public sealed class SeedDataService(
    ElevenDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IOptions<SeedOptions> seedOptions,
    IDateTimeProvider dateTimeProvider) : ISeedDataService
{
    public const string DemoInstructorEmail = "instructor.demo@eleven.local";
    public const string DemoCourseSlug = "demo-dotnet-backend";
    public const string DemoCohortCode = "DEMO-2026-A";
    public const string DemoStudent1Email = "student1.demo@eleven.local";
    public const string DemoStudent2Email = "student2.demo@eleven.local";

    public async Task SeedDemoDataAsync(CancellationToken ct = default)
    {
        var password = seedOptions.Value.DemoUserPassword;
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Seeding:DemoUserPassword is not configured. Provide a password via user-secrets or environment variables when Seeding:DemoDataEnabled is true.");
        }

        var now = dateTimeProvider.UtcNowOffset;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        // 1. Instructor user + profile
        var instructorUser = await EnsureUserAsync(
            DemoInstructorEmail, "Demo", "Instructor", Roles.Instructor, password);

        var instructor = await dbContext.Instructors
            .Include(i => i.Translations)
            .FirstOrDefaultAsync(i => i.UserId == instructorUser.Id, ct);

        if (instructor is null)
        {
            instructor = new Instructor
            {
                Id = Guid.NewGuid(),
                UserId = instructorUser.Id,
                DisplayOrder = 1,
                IsActive = true,
                CreatedAt = now,
                Translations =
                [
                    new InstructorTranslation
                    {
                        Id = Guid.NewGuid(),
                        LanguageCode = "ar",
                        Name = "م. أحمد demo",
                        Bio = "مهندس برمجيات أول متخصص في دوت نت.",
                        Specialization = "تطوير الباك إند"
                    },
                    new InstructorTranslation
                    {
                        Id = Guid.NewGuid(),
                        LanguageCode = "en",
                        Name = "Eng. Ahmed Demo",
                        Bio = "Senior .NET backend architect and instructor.",
                        Specialization = "Backend Engineering"
                    }
                ]
            };
            dbContext.Instructors.Add(instructor);
            await dbContext.SaveChangesAsync(ct);
        }

        // 2. Published bilingual Course + CourseInstructor
        var course = await dbContext.Courses
            .Include(c => c.Translations)
            .Include(c => c.Instructors)
            .FirstOrDefaultAsync(c => c.Slug == DemoCourseSlug, ct);

        if (course is null)
        {
            course = new Course
            {
                Id = Guid.NewGuid(),
                Slug = DemoCourseSlug,
                DisplayOrder = 1,
                IsPublished = true,
                CreatedAt = now,
                Translations =
                [
                    new CourseTranslation
                    {
                        Id = Guid.NewGuid(),
                        LanguageCode = "ar",
                        Title = "تطوير تطبيقات الباك إند بـ .NET 10",
                        Description = "دورة تطبيقية شاملة لبناء واجهات برمجة التطبيقات.",
                        ShortDescription = "باك إند .NET 10"
                    },
                    new CourseTranslation
                    {
                        Id = Guid.NewGuid(),
                        LanguageCode = "en",
                        Title = ".NET 10 Backend Engineering",
                        Description = "Hands-on Clean Architecture & ASP.NET Core Web APIs.",
                        ShortDescription = ".NET 10 Backend"
                    }
                ]
            };
            dbContext.Courses.Add(course);
            await dbContext.SaveChangesAsync(ct);
        }

        var hasCourseInstructor = await dbContext.CourseInstructors
            .AnyAsync(ci => ci.CourseId == course.Id && ci.InstructorId == instructor.Id, ct);
        if (!hasCourseInstructor)
        {
            dbContext.CourseInstructors.Add(new CourseInstructor
            {
                CourseId = course.Id,
                InstructorId = instructor.Id,
                DisplayOrder = 1,
                IsPrimary = true
            });
            await dbContext.SaveChangesAsync(ct);
        }

        // 3. Monthly PricingPlan (3 installments, 3000.00 EGP)
        var plan = await dbContext.PricingPlans
            .FirstOrDefaultAsync(p => p.CourseId == course.Id && p.Type == PricingPlanType.Monthly, ct);
        if (plan is null)
        {
            plan = new PricingPlan
            {
                Id = Guid.NewGuid(),
                CourseId = course.Id,
                Type = PricingPlanType.Monthly,
                Price = 3000.00m,
                InstallmentsCount = 3,
                IsActive = true
            };
            dbContext.PricingPlans.Add(plan);
            await dbContext.SaveChangesAsync(ct);
        }

        // 4. Open Cohort + 2 Sessions
        var cohort = await dbContext.Cohorts
            .FirstOrDefaultAsync(c => c.CourseId == course.Id && c.Code == DemoCohortCode, ct);
        if (cohort is null)
        {
            cohort = new Cohort
            {
                Id = Guid.NewGuid(),
                CourseId = course.Id,
                Code = DemoCohortCode,
                StartDate = today,
                EndDate = today.AddMonths(3),
                Capacity = 25,
                Status = CohortStatus.Open,
                CreatedAt = now
            };
            dbContext.Cohorts.Add(cohort);
            await dbContext.SaveChangesAsync(ct);
        }
        else if (cohort.Status != CohortStatus.Open)
        {
            cohort.Status = CohortStatus.Open;
            await dbContext.SaveChangesAsync(ct);
        }

        var existingSessionsCount = await dbContext.Sessions
            .CountAsync(s => s.CohortId == cohort.Id, ct);
        if (existingSessionsCount == 0)
        {
            dbContext.Sessions.AddRange(
                new Session
                {
                    Id = Guid.NewGuid(),
                    CohortId = cohort.Id,
                    Title = "Orientation & Architecture Overview",
                    Type = SessionType.Live,
                    StartsAt = now.AddDays(1),
                    EndsAt = now.AddDays(1).AddHours(2),
                    DisplayOrder = 1,
                    CreatedAt = now
                },
                new Session
                {
                    Id = Guid.NewGuid(),
                    CohortId = cohort.Id,
                    Title = "EF Core & Clean Domain Modeling Workshop",
                    Type = SessionType.InPerson,
                    StartsAt = now.AddDays(4),
                    EndsAt = now.AddDays(4).AddHours(2),
                    DisplayOrder = 2,
                    CreatedAt = now
                });
            await dbContext.SaveChangesAsync(ct);
        }

        // 5. 2 Student users + Enrollments + Installments
        var student1 = await EnsureUserAsync(DemoStudent1Email, "Demo", "StudentOne", Roles.Student, password);
        var student2 = await EnsureUserAsync(DemoStudent2Email, "Demo", "StudentTwo", Roles.Student, password);

        await EnsureEnrollmentAsync(student1.Id, cohort.Id, plan.Id, today, now, ct);
        await EnsureEnrollmentAsync(student2.Id, cohort.Id, plan.Id, today, now, ct);

        var activeEnrolledCount = await dbContext.Enrollments
            .CountAsync(e => e.CohortId == cohort.Id && e.Status == EnrollmentStatus.Active, ct);
        if (cohort.EnrolledCount != activeEnrolledCount)
        {
            dbContext.Entry(cohort).Property(c => c.EnrolledCount).CurrentValue = activeEnrolledCount;
            await dbContext.SaveChangesAsync(ct);
        }
    }

    private async Task<ApplicationUser> EnsureUserAsync(
        string email,
        string firstName,
        string lastName,
        string roleName,
        string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FirstName = firstName,
                LastName = lastName,
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                IsActive = true
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create demo user '{email}': {string.Join(", ", result.Errors.Select(e => e.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(user, roleName))
        {
            await userManager.AddToRoleAsync(user, roleName);
        }

        return user;
    }

    private async Task EnsureEnrollmentAsync(
        Guid studentId,
        Guid cohortId,
        Guid planId,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var exists = await dbContext.Enrollments
            .AnyAsync(e => e.StudentId == studentId && e.CohortId == cohortId, ct);
        if (exists)
        {
            return;
        }

        var snapshot = new SnapshotPriceData(
            planType: PricingPlanType.Monthly,
            subtotal: 3000.00m,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: 3000.00m,
            installments: [1000.00m, 1000.00m, 1000.00m],
            currency: "EGP",
            calculatedAt: now);

        var enrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            CohortId = cohortId,
            PlanId = planId,
            Status = EnrollmentStatus.Active,
            SnapshotPriceData = snapshot,
            EnrolledAt = now,
            Installments =
            [
                new Installment
                {
                    Id = Guid.NewGuid(),
                    Sequence = 1,
                    DueDate = today,
                    Amount = 1000.00m,
                    PaidAmount = 0m,
                    Status = InstallmentStatus.Pending,
                    CreatedAt = now
                },
                new Installment
                {
                    Id = Guid.NewGuid(),
                    Sequence = 2,
                    DueDate = today.AddMonths(1),
                    Amount = 1000.00m,
                    PaidAmount = 0m,
                    Status = InstallmentStatus.Pending,
                    CreatedAt = now
                },
                new Installment
                {
                    Id = Guid.NewGuid(),
                    Sequence = 3,
                    DueDate = today.AddMonths(2),
                    Amount = 1000.00m,
                    PaidAmount = 0m,
                    Status = InstallmentStatus.Pending,
                    CreatedAt = now
                }
            ]
        };

        dbContext.Enrollments.Add(enrollment);
        await dbContext.SaveChangesAsync(ct);
    }
}
