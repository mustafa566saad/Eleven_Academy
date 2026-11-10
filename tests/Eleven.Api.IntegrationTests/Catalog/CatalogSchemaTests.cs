using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Catalog;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Catalog
{
    public class CatalogSchemaTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
    {
        [Fact]
        public async Task MigrationApplies_AndSchemaSupportsAllM3Entities_OnTestcontainersSql()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

            // 1. Seed Instructor
            var instructor = new Instructor
            {
                Id = Guid.NewGuid(),
                DisplayOrder = 1,
                IsActive = true,
                Translations = new List<InstructorTranslation>
                {
                    new() { LanguageCode = "ar", Name = "د. أحمد", Bio = "سيرة ذاتية" },
                    new() { LanguageCode = "en", Name = "Dr. Ahmed", Bio = "Biography" }
                }
            };
            db.Instructors.Add(instructor);
            await db.SaveChangesAsync();

            // 2. Seed Course with translations
            var course = await CatalogTestData.SeedCourseAsync(
                db,
                slug: $"catalog-schema-test-{Guid.NewGuid():N}",
                titleAr: "دورة البنية التحتية",
                titleEn: "Catalog Schema Course",
                isPublished: true,
                displayOrder: 1);

            // 3. Link Course and Instructor
            var courseInstructor = new CourseInstructor
            {
                CourseId = course.Id,
                InstructorId = instructor.Id,
                DisplayOrder = 1,
                IsPrimary = true
            };
            db.CourseInstructors.Add(courseInstructor);
            await db.SaveChangesAsync();

            // 4. Seed Cohort with private setter EnrolledCount
            var cohort = await CatalogTestData.SeedCohortAsync(
                db,
                courseId: course.Id,
                code: "M3-COH-01",
                enrolledCount: 15,
                status: CohortStatus.Open,
                capacity: 30);

            // 5. Seed Session
            var session = await CatalogTestData.SeedSessionAsync(
                db,
                cohortId: cohort.Id,
                title: "Architecture Session",
                type: SessionType.Live,
                displayOrder: 1);

            // 6. Seed Recording
            var recording = await CatalogTestData.SeedRecordingAsync(
                db,
                sessionId: session.Id,
                url: "https://example.com/recordings/session.mp4",
                durationSeconds: 3600);

            // Verify retrieval with graph navigation
            var retrievedCourse = await db.Courses
                .AsNoTracking()
                .Include(c => c.Translations)
                .Include(c => c.Instructors)
                .Include(c => c.Cohorts)
                    .ThenInclude(co => co.Sessions)
                        .ThenInclude(s => s.Recordings)
                .FirstOrDefaultAsync(c => c.Id == course.Id);

            retrievedCourse.Should().NotBeNull();
            retrievedCourse!.Translations.Should().HaveCount(2);
            retrievedCourse.Instructors.Should().HaveCount(1);
            retrievedCourse.Instructors.First().InstructorId.Should().Be(instructor.Id);
            retrievedCourse.Instructors.First().IsPrimary.Should().BeTrue();

            retrievedCourse.Cohorts.Should().HaveCount(1);
            var retrievedCohort = retrievedCourse.Cohorts.First();
            retrievedCohort.Code.Should().Be("M3-COH-01");
            retrievedCohort.EnrolledCount.Should().Be(15);
            retrievedCohort.Status.Should().Be(CohortStatus.Open);
            retrievedCohort.Capacity.Should().Be(30);

            retrievedCohort.Sessions.Should().HaveCount(1);
            var retrievedSession = retrievedCohort.Sessions.First();
            retrievedSession.Title.Should().Be("Architecture Session");
            retrievedSession.Type.Should().Be(SessionType.Live);

            retrievedSession.Recordings.Should().HaveCount(1);
            retrievedSession.Recordings.First().Id.Should().Be(recording.Id);
            retrievedSession.Recordings.First().DurationSeconds.Should().Be(3600);
        }

        [Fact]
        public void AddCatalogServices_RegistersDummyService_FromCatalogNamespace()
        {
            var services = new ServiceCollection();

            // Scan test assembly which contains DummyCatalogDeletionGuard in namespace Eleven.Infrastructure.Catalog
            services.AddCatalogServices(
                infrastructureAssembly: typeof(CatalogSchemaTests).Assembly,
                applicationAssembly: typeof(IDeletionGuard<>).Assembly);

            var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            var guard = scope.ServiceProvider.GetService<IDeletionGuard<Course>>();
            guard.Should().NotBeNull();
            guard.Should().BeOfType<Eleven.Infrastructure.Catalog.DummyCatalogDeletionGuard>();
        }
    }
}

namespace Eleven.Infrastructure.Catalog
{
    public class DummyCatalogDeletionGuard : IDeletionGuard<Course>
    {
        public Task<Result> CanDeleteAsync(Guid id, CancellationToken ct = default)
        {
            return Task.FromResult(Result.Success());
        }
    }
}
