using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Common;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Common;

public class DisplayOrderReordererTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly IServiceScopeFactory _scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();

    private async Task<Instructor> CreateTestInstructorAsync(ElevenDbContext db, int displayOrder, bool isActive)
    {
        var instructor = new Instructor
        {
            Id = Guid.NewGuid(),
            DisplayOrder = displayOrder,
            IsActive = isActive,
            CreatedAt = DateTimeOffset.UtcNow,
            Translations =
            [
                new InstructorTranslation
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Name = $"أستاذ {Guid.NewGuid():N}"
                }
            ]
        };

        db.Instructors.Add(instructor);
        await db.SaveChangesAsync();
        return instructor;
    }

    [Fact]
    public async Task ReorderAsync_ExactSet_UpdatesDisplayOrderCorrectly()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        var inst1 = await CreateTestInstructorAsync(db, 10, true);
        var inst2 = await CreateTestInstructorAsync(db, 20, true);
        var inst3 = await CreateTestInstructorAsync(db, 30, true);

        var targetIds = new[] { inst1.Id, inst2.Id, inst3.Id };
        var scopedQuery = db.Instructors.Where(i => targetIds.Contains(i.Id));

        // Act: Reverse order [inst3, inst1, inst2]
        var orderedIds = new List<Guid> { inst3.Id, inst1.Id, inst2.Id };
        var result = await reorderer.ReorderAsync(scopedQuery, orderedIds);

        // Assert
        result.IsSuccess.Should().BeTrue();

        var refreshed1 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == inst1.Id);
        var refreshed2 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == inst2.Id);
        var refreshed3 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == inst3.Id);

        refreshed3.DisplayOrder.Should().Be(1);
        refreshed1.DisplayOrder.Should().Be(2);
        refreshed2.DisplayOrder.Should().Be(3);
    }

    [Fact]
    public async Task ReorderAsync_DuplicateIds_Rejected()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        var inst1 = await CreateTestInstructorAsync(db, 1, true);
        var inst2 = await CreateTestInstructorAsync(db, 2, true);

        var targetIds = new[] { inst1.Id, inst2.Id };
        var scopedQuery = db.Instructors.Where(i => targetIds.Contains(i.Id));

        // Act: duplicate inst1
        var orderedIds = new List<Guid> { inst1.Id, inst1.Id };
        var result = await reorderer.ReorderAsync(scopedQuery, orderedIds);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Reorder.DuplicateIds");
    }

    [Fact]
    public async Task ReorderAsync_MissingIds_Rejected()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        var inst1 = await CreateTestInstructorAsync(db, 1, true);
        var inst2 = await CreateTestInstructorAsync(db, 2, true);
        var inst3 = await CreateTestInstructorAsync(db, 3, true);

        var targetIds = new[] { inst1.Id, inst2.Id, inst3.Id };
        var scopedQuery = db.Instructors.Where(i => targetIds.Contains(i.Id));

        // Act: pass only 2 IDs out of 3 in scope
        var orderedIds = new List<Guid> { inst1.Id, inst2.Id };
        var result = await reorderer.ReorderAsync(scopedQuery, orderedIds);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Reorder.MissingIds");
    }

    [Fact]
    public async Task ReorderAsync_ExtraIds_Rejected()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        var inst1 = await CreateTestInstructorAsync(db, 1, true);
        var inst2 = await CreateTestInstructorAsync(db, 2, true);

        var targetIds = new[] { inst1.Id, inst2.Id };
        var scopedQuery = db.Instructors.Where(i => targetIds.Contains(i.Id));

        // Act: pass extra unknown ID
        var orderedIds = new List<Guid> { inst1.Id, inst2.Id, Guid.NewGuid() };
        var result = await reorderer.ReorderAsync(scopedQuery, orderedIds);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Reorder.ExtraIds");
    }

    [Fact]
    public async Task ReorderAsync_ScopedToSubset_LeavesOtherRowsUntouched()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        // Group A (in scope)
        var instA1 = await CreateTestInstructorAsync(db, 10, true);
        var instA2 = await CreateTestInstructorAsync(db, 20, true);

        // Group B (outside scope)
        var instB1 = await CreateTestInstructorAsync(db, 99, false);
        var instB2 = await CreateTestInstructorAsync(db, 100, false);

        var groupAIds = new[] { instA1.Id, instA2.Id };
        var scopedQuery = db.Instructors.Where(i => groupAIds.Contains(i.Id));

        // Act: reorder group A only
        var orderedIds = new List<Guid> { instA2.Id, instA1.Id };
        var result = await reorderer.ReorderAsync(scopedQuery, orderedIds);

        // Assert
        result.IsSuccess.Should().BeTrue();

        var refreshedA1 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instA1.Id);
        var refreshedA2 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instA2.Id);
        refreshedA2.DisplayOrder.Should().Be(1);
        refreshedA1.DisplayOrder.Should().Be(2);

        // Group B must be completely untouched
        var refreshedB1 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instB1.Id);
        var refreshedB2 = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instB2.Id);
        refreshedB1.DisplayOrder.Should().Be(99);
        refreshedB2.DisplayOrder.Should().Be(100);
    }

    [Fact]
    public async Task GetNextOrderAsync_ReturnsMaxPlusOne()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var reorderer = new DisplayOrderReorderer(db);

        var uniquePrefix = Guid.NewGuid().ToString("N");
        var inst1 = new Instructor
        {
            Id = Guid.NewGuid(),
            DisplayOrder = 42,
            IsActive = true,
            CreatedBy = uniquePrefix,
            Translations = [new InstructorTranslation { Id = Guid.NewGuid(), LanguageCode = "ar", Name = "اختبار" }]
        };
        db.Instructors.Add(inst1);
        await db.SaveChangesAsync();

        var scopedQuery = db.Instructors.Where(i => i.CreatedBy == uniquePrefix);
        var nextOrder = await reorderer.GetNextOrderAsync(scopedQuery);

        nextOrder.Should().Be(43);
    }
}
