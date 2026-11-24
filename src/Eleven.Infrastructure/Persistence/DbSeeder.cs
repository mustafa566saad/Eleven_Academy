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
                if (dbContext.Database.IsRelational())
                {
                    await dbContext.Database.MigrateAsync();
                }

                // 1. Seed Permissions
                await SeedPermissionsAsync(dbContext);

                // 2. Seed System Roles and Role-Permissions
                await SeedRolesAndPermissionsAsync(dbContext, roleManager);

                // 3. Seed Default SuperAdmin User
                await SeedSuperAdminAsync(userManager, configuration);

                // 4. Seed Bilingual Site Settings
                await SeedSiteSettingsAsync(dbContext);

                logger.LogInformation("Database seeded successfully with initial identity, dynamic RBAC, SuperAdmin, and SiteSettings.");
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

        var newPermissions = new List<Permission>();
        foreach (var code in missingCodes)
        {
            var parts = code.Split('.');
            var module = parts.Length > 0 ? parts[0] : "general";
            var action = parts.Length > 1 ? parts[1] : "access";
            var description = $"Grants permission to {action} in {module} module.";

            var perm = new Permission
            {
                Id = Guid.NewGuid(),
                Code = code,
                Description = description,
                Module = module
            };
            dbContext.Permissions.Add(perm);
            newPermissions.Add(perm);
        }

        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Concurrently seeded by another test fixture
        }

        // Grant newly created permissions to existing built-in roles ONLY at creation moment
        var adminRole = await dbContext.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Admin);
        var superAdminRole = await dbContext.Roles.FirstOrDefaultAsync(r => r.Name == Roles.SuperAdmin);
        var instructorRole = await dbContext.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Instructor);

        if (adminRole is not null || superAdminRole is not null || instructorRole is not null)
        {
            var instructorGrantedCodes = new HashSet<string>
            {
                Permissions.MaterialsManage,
                Permissions.AssignmentsManage,
                Permissions.SubmissionsGrade,
                Permissions.AttendanceMark,
                Permissions.EvaluationsManage
            };

            foreach (var perm in newPermissions)
            {
                if (superAdminRole is not null)
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = superAdminRole.Id,
                        PermissionId = perm.Id
                    });
                }

                if (adminRole is not null && perm.Code != Permissions.RolesManage)
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = adminRole.Id,
                        PermissionId = perm.Id
                    });
                }

                if (instructorRole is not null && instructorGrantedCodes.Contains(perm.Code))
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = instructorRole.Id,
                        PermissionId = perm.Id
                    });
                }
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
    }

    private static async Task SeedRolesAndPermissionsAsync(
        ElevenDbContext dbContext,
        RoleManager<ApplicationRole> roleManager)
    {
        var allPermissions = await dbContext.Permissions.ToListAsync();

        // SuperAdmin: Full access to all permissions
        await EnsureRoleWithPermissionsAsync(
            roleManager,
            dbContext,
            Roles.SuperAdmin,
            "Full system administrator with unrestricted access.",
            allPermissions);

        // Admin: Operational administrative access (all except RolesManage)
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
            Permissions.FilesAdmin,
            Permissions.MaterialsManage,
            Permissions.AssignmentsManage,
            Permissions.SubmissionsGrade,
            Permissions.AttendanceMark,
            Permissions.EvaluationsManage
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

            foreach (var p in permissions)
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
    }

    private static async Task SeedSuperAdminAsync(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration)
    {
        var superAdminSection = configuration.GetSection("SuperAdmin");
        var email = superAdminSection["Email"];
        var password = superAdminSection["Password"];
        var firstName = superAdminSection["FirstName"] ?? "Super";
        var lastName = superAdminSection["LastName"] ?? "Admin";
        var phone = superAdminSection["Phone"];

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new InvalidOperationException(
                "SuperAdmin:Email is not configured. Set it via user-secrets or environment variable.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "SuperAdmin:Password is not configured. Set it via user-secrets or environment variable.");
        }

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

    private static async Task SeedSiteSettingsAsync(ElevenDbContext dbContext)
    {
        var defaultSettings = new (string Key, string ValueType, bool IsPublic, string Description, string ArValue, string EnValue)[]
        {
            (
                "academy.name",
                "Text",
                true,
                "Official academy name displayed across headers and metadata.",
                "أكاديمية إليفن",
                "Eleven Academy"
            ),
            (
                "about.text",
                "Text",
                true,
                "Brief description of the academy mission and philosophy.",
                "أكاديمية رائدة في تدريب وتطوير مهندسي البرمجيات والذكاء الاصطناعي وفق أحدث معايير السوق العالمية.",
                "A premier software engineering and artificial intelligence academy empowering developers with world-class skills."
            ),
            (
                "hero.copy",
                "Text",
                true,
                "Hero headline for landing page banner.",
                "انطلق في مسيرتك البرمجية الاحترافية مع خبراء الصناعة العالميين.",
                "Launch your professional tech career with top industry experts."
            ),
            (
                "contact.phone",
                "Text",
                true,
                "Main support and inquiry phone number.",
                "+201031178734",
                "+201011024763"
            ),
            (
                "contact.email",
                "Text",
                true,
                "Primary contact email address.",
                "elevenacademy11m@gmail.com",
                "elevenacademy11m@gmail.com"
            ),
            (
                "contact.address",
                "Text",
                true,
                "Physical headquarters address.",
                "الأسكندرية, جمهورية مصر العربيه",
                "Alexandria, Egypt"
            ),
            (
                "social.links",
                "Json",
                true,
                "Official social media channels in JSON format.",
                "{\"facebook\":\"https://www.facebook.com/profile.php?id=61595534802702\",\"linkedin\":\"https://www.linkedin.com/company/eleven-academy-11\",\"instgram\":\"https://www.instagram.com/elevenacademy.eg?exln=MW45bzludGowbWkwNA==\"}",
                "{\"facebook\":\"https://www.facebook.com/profile.php?id=61595534802702\",\"linkedin\":\"https://www.linkedin.com/company/eleven-academy-11\",\"instgram\":\"https://www.instagram.com/elevenacademy.eg?exln=MW45bzludGowbWkwNA==\"}"
            ),
            (
                "working.hours",
                "Text",
                true,
                "Support and campus operational working hours.",
                "السبت - الخميس: 9:00 ص - 9:00 م",
                "Sat - Thu: 9:00 AM - 9:00 PM"
            )
        };

        var existingKeys = await dbContext.SiteSettings
            .Include(s => s.Translations)
            .ToDictionaryAsync(s => s.Key, StringComparer.OrdinalIgnoreCase);

        var changed = false;

        foreach (var def in defaultSettings)
        {
            if (!existingKeys.TryGetValue(def.Key, out var setting))
            {
                var newSetting = new SiteSetting
                {
                    Id = Guid.NewGuid(),
                    Key = def.Key,
                    ValueType = def.ValueType,
                    IsPublic = def.IsPublic,
                    Description = def.Description,
                    CreatedAt = DateTimeOffset.UtcNow,
                    Translations = new List<SiteSettingTranslation>
                    {
                        new()
                        {
                            Id = Guid.NewGuid(),
                            LanguageCode = "ar",
                            Value = def.ArValue
                        },
                        new()
                        {
                            Id = Guid.NewGuid(),
                            LanguageCode = "en",
                            Value = def.EnValue
                        }
                    }
                };
                dbContext.SiteSettings.Add(newSetting);
                changed = true;
            }
            else
            {
                if (!setting.Translations.Any(t => t.LanguageCode.Equals("ar", StringComparison.OrdinalIgnoreCase)))
                {
                    setting.Translations.Add(new SiteSettingTranslation
                    {
                        Id = Guid.NewGuid(),
                        SiteSettingId = setting.Id,
                        LanguageCode = "ar",
                        Value = def.ArValue
                    });
                    changed = true;
                }

                if (!setting.Translations.Any(t => t.LanguageCode.Equals("en", StringComparison.OrdinalIgnoreCase)))
                {
                    setting.Translations.Add(new SiteSettingTranslation
                    {
                        Id = Guid.NewGuid(),
                        SiteSettingId = setting.Id,
                        LanguageCode = "en",
                        Value = def.EnValue
                    });
                    changed = true;
                }
            }
        }

        // Seed non-translated setting GraceDays = 3 (idempotent)
        if (!existingKeys.TryGetValue("GraceDays", out var graceDaysSetting))
        {
            dbContext.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "GraceDays",
                ValueType = "Number",
                Value = "3",
                IsPublic = false,
                Description = "Grace period in days before overdue installments block student access.",
                CreatedAt = DateTimeOffset.UtcNow
            });
            changed = true;
        }
        else if (graceDaysSetting.Value is null)
        {
            graceDaysSetting.Value = "3";
            changed = true;
        }

        // Seed non-translated setting EnforcePaymentBlock = "false" (idempotent)
        if (!existingKeys.TryGetValue("EnforcePaymentBlock", out var enforceSetting))
        {
            dbContext.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "EnforcePaymentBlock",
                ValueType = "Boolean",
                Value = "false",
                IsPublic = false,
                Description = "Master switch controlling whether overdue installments block student access.",
                CreatedAt = DateTimeOffset.UtcNow
            });
            changed = true;
        }
        else if (enforceSetting.Value is null)
        {
            enforceSetting.Value = "false";
            changed = true;
        }

        if (changed)
        {
            try
            {
                await dbContext.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Idempotent catch in case of concurrent fixture runs
            }
        }
    }
}