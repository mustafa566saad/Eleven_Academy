using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class PricingSchemaIntegrationTests : IAsyncLifetime
{
    private MsSqlContainer? _container;
    private ElevenDbContext _dbContext = null!;
    private string _connectionString = null!;
    private bool _isUsingContainer;

    public async Task InitializeAsync()
    {
        try
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
            await _container.StartAsync();
            _connectionString = _container.GetConnectionString();
            _isUsingContainer = true;
        }
        catch (Exception)
        {
            // When Docker daemon is unavailable, fallback to an isolated temporary database on local SQL Server
            var testDbName = $"ElevenAcademy_PricingTest_{Guid.NewGuid():N}";
            _connectionString = $"Server=.;Database={testDbName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";
            _isUsingContainer = false;
        }

        var options = new DbContextOptionsBuilder<ElevenDbContext>()
            .UseSqlServer(_connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ElevenDbContext).Assembly.FullName);
            })
            .Options;

        _dbContext = new ElevenDbContext(options);
    }

    public async Task DisposeAsync()
    {
        if (!_isUsingContainer)
        {
            try
            {
                await _dbContext.Database.EnsureDeletedAsync();
            }
            catch
            {
                // Ignored during test cleanup
            }
        }

        await _dbContext.DisposeAsync();

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    [Fact]
    public async Task Migration_AppliesSuccessfullyOnTestcontainersSql()
    {
        await _dbContext.Database.MigrateAsync();

        var pendingMigrations = await _dbContext.Database.GetPendingMigrationsAsync();
        pendingMigrations.Should().BeEmpty();
    }

    [Fact]
    public async Task DiscountCode_UniquenessIsEnforced_AndSoftDeletedCodeCanBeReused()
    {
        await _dbContext.Database.MigrateAsync();

        var code = "UNIQUE2026";
        var discount1 = new Discount
        {
            Code = code,
            Name = "Initial Discount",
            Type = DiscountType.Percentage,
            Value = 10m,
            Scope = DiscountScope.All,
            IsActive = true
        };

        _dbContext.Discounts.Add(discount1);
        await _dbContext.SaveChangesAsync();

        // Adding another active discount with the same code must fail uniqueness constraint
        var discountDuplicate = new Discount
        {
            Code = code,
            Name = "Duplicate Discount",
            Type = DiscountType.FixedAmount,
            Value = 50m,
            Scope = DiscountScope.All,
            IsActive = true
        };

        _dbContext.Discounts.Add(discountDuplicate);
        var actDuplicate = () => _dbContext.SaveChangesAsync();
        await actDuplicate.Should().ThrowAsync<DbUpdateException>();

        _dbContext.ChangeTracker.Clear();

        // Soft-delete the first discount
        var existing = await _dbContext.Discounts.FirstAsync(d => d.Code == code);
        _dbContext.Discounts.Remove(existing);
        await _dbContext.SaveChangesAsync();

        // Now adding another discount with the same code must succeed because the first is soft-deleted
        var discountReused = new Discount
        {
            Code = code,
            Name = "Reused Code Discount",
            Type = DiscountType.Percentage,
            Value = 20m,
            Scope = DiscountScope.All,
            IsActive = true
        };

        _dbContext.Discounts.Add(discountReused);
        var actReused = () => _dbContext.SaveChangesAsync();
        await actReused.Should().NotThrowAsync();
    }
}
