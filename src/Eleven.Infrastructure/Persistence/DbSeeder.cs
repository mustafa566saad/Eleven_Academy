using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Persistence;

public static class DbSeeder
{
    private static readonly SemaphoreSlim _seedLock = new(1, 1);

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        await _seedLock.WaitAsync();
        try
        {
            using var scope = serviceProvider.CreateScope();
            var services = scope.ServiceProvider;
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));
            var dbContext = services.GetRequiredService<ElevenDbContext>();
            var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var configuration = services.GetRequiredService<IConfiguration>();

            try
            {
                // 1. Seed Permissions
                await SeedPermissionsAsync(dbContext);

                // 2. Seed System Roles and Role-Permissions
                await SeedRolesAndPermissionsAsync(dbContext, roleManager);

                // 3. Seed Default SuperAdmin User
                await SeedSuperAdminAsync(userManager, configuration);

                logger.LogInformation("Database seeded successfully with initial identity, dynamic RBAC, and SuperAdmin.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "An error occurred while seeding the database.");
                // In concurrent tests or already seeded databases, do not crash host if duplicate key was inserted concurrently
                if (!ex.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
                {
                    throw;
                }
            }
        }
        finally
        {
            _seedLock.Release();
        }
    }

    private static async Task SeedPermissionsAsync(ElevenDbContext dbContext)
    {
        var existingCodes = await dbContext.Permissions.Select(p => p.Code).ToListAsync();
        var missingCodes = Permissions.All.Distinct().Except(existingCodes).ToList();

        if (missingCodes.Count == 0)
        {
            return;
        }

        foreach (var code in missingCodes)
        {
            var parts = code.Split('.');
            var module = parts.Length > 0 ? parts[0] : "general";
            var action = parts.Length > 1 ? parts[1] : "access";
            var description = $"Grants permission to {action} in {module} module.";

            dbContext.Permissions.Add(new Permission
            {
                Id = Guid.NewGuid(),
                Code = code,
                Description = description,
                Module = module
            });
        }

        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Concurrently seeded by another test fixture
        }
    }

    private static async Task SeedRolesAndPermissionsAsync(
        ElevenDbContext dbContext,
        RoleManager<ApplicationRole> roleManager)
    {
        var allPermissions = await dbContext.Permissions.ToListAsync();

        // SuperAdmin: Full access to all 32 permissions
        await EnsureRoleWithPermissionsAsync(
            roleManager,
            dbContext,
            Roles.SuperAdmin,
            "Full system administrator with unrestricted access.",
            allPermissions);

        // Admin: Operational administrative access
        var adminPermissions = allPermissions.Where(p => p.Code != Permissions.RolesManage).ToList();
        await EnsureRoleWithPermissionsAsync(
            roleManager,
            dbContext,
            Roles.Admin,
            "Administrator with operations and user management access.",
            adminPermissions);

        // Instructor: Teaching, cohort, and course access
        var instructorCodes = new HashSet<string>
        {
            Permissions.CoursesRead,
            Permissions.CohortsRead,
            Permissions.SessionsRead,
            Permissions.SessionsWrite,
            Permissions.AnnouncementsRead,
            Permissions.AnnouncementsWrite,
            Permissions.FilesAdmin
        };
        var instructorPermissions = allPermissions.Where(p => instructorCodes.Contains(p.Code)).ToList();
        await EnsureRoleWithPermissionsAsync(
            roleManager,
            dbContext,
            Roles.Instructor,
            "Instructor with session management, grading, and content delivery access.",
            instructorPermissions);

        // Student: Learner access to enrolled modules
        var studentCodes = new HashSet<string>
        {
            Permissions.CoursesRead,
            Permissions.AnnouncementsRead
        };
        var studentPermissions = allPermissions.Where(p => studentCodes.Contains(p.Code)).ToList();
        await EnsureRoleWithPermissionsAsync(
            roleManager,
            dbContext,
            Roles.Student,
            "Student account with access to enrolled cohorts, sessions, and submissions.",
            studentPermissions);
    }

    private static async Task EnsureRoleWithPermissionsAsync(
        RoleManager<ApplicationRole> roleManager,
        ElevenDbContext dbContext,
        string roleName,
        string description,
        List<Permission> permissions)
    {
        var role = await roleManager.FindByNameAsync(roleName);
        if (role is null)
        {
            role = new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = roleName,
                Description = description,
                IsSystem = true
            };
            await roleManager.CreateAsync(role);
        }

        var existingPermissionIds = await dbContext.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .Select(rp => rp.PermissionId)
            .ToListAsync();

        var missingPermissions = permissions.Where(p => !existingPermissionIds.Contains(p.Id)).ToList();
        foreach (var p in missingPermissions)
        {
            dbContext.RolePermissions.Add(new RolePermission
            {
                RoleId = role.Id,
                PermissionId = p.Id
            });
        }

        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Concurrently seeded
        }
    }

    private static async Task SeedSuperAdminAsync(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration)
    {
        var superAdminSection = configuration.GetSection("SuperAdmin");
        var email = superAdminSection["Email"] ?? "elevenacademy11m@gmail.com";
        var password = superAdminSection["Password"] ?? "Mustafa11eleven2027";
        var firstName = superAdminSection["FirstName"] ?? "Mustafa";
        var lastName = superAdminSection["LastName"] ?? "Eleven";
        var phone = superAdminSection["Phone"] ?? "+201031178734";

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser is null)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FirstName = firstName,
                LastName = lastName,
                Phone = phone,
                PhoneNumber = phone,
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                IsActive = true
            };

            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                // In concurrent tests, user might have just been created by another fixture
                if (!createResult.Errors.Any(e => e.Code == "DuplicateUserName" || e.Code == "DuplicateEmail"))
                {
                    throw new InvalidOperationException(
                        $"Failed to create SuperAdmin user: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");
                }
            }
            else
            {
                await userManager.AddToRoleAsync(user, Roles.SuperAdmin);
            }
        }
        else
        {
            if (!await userManager.IsInRoleAsync(existingUser, Roles.SuperAdmin))
            {
                await userManager.AddToRoleAsync(existingUser, Roles.SuperAdmin);
            }
        }
    }
}