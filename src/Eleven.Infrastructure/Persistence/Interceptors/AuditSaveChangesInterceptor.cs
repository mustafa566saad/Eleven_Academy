using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Auditing;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Eleven.Infrastructure.Persistence.Interceptors;

public sealed class AuditSaveChangesInterceptor(
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService? currentUserService = null,
    IHttpContextAccessor? httpContextAccessor = null) : SaveChangesInterceptor
{
    private static readonly HashSet<Type> ExcludedEntityTypes =
    [
        typeof(AuditLog),
        typeof(RefreshToken),
        typeof(IdentityUserToken<Guid>),
        typeof(IdentityUserLogin<Guid>),
        typeof(IdentityUserClaim<Guid>),
        typeof(IdentityRoleClaim<Guid>)
    ];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ApplyAuditing(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditing(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAuditing(DbContext? dbContext)
    {
        if (dbContext is null)
        {
            return;
        }

        var now = dateTimeProvider.UtcNowOffset;
        var userId = currentUserService?.UserId;
        var changedBy = userId?.ToString();

        // 1. Populate IAuditable fields for all tracked entities
        foreach (var entry in dbContext.ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                {
                    entry.Entity.CreatedAt = now;
                }

                if (string.IsNullOrWhiteSpace(entry.Entity.CreatedBy) && changedBy is not null)
                {
                    entry.Entity.CreatedBy = changedBy;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;

                if (changedBy is not null)
                {
                    entry.Entity.UpdatedBy = changedBy;
                }
            }
        }

        // 2. Capture AuditLog entries only when an authenticated user initiates the write
        if (userId is null)
        {
            if (!dbContext.ChangeTracker.Entries<Domain.Admissions.EnrollmentRequest>().Any(e => e.State == EntityState.Modified)) return;
            changedBy = "admissions-worker";
        }

        var ipAddress = httpContextAccessor?.HttpContext?.Connection?.RemoteIpAddress?.ToString();
        if (ipAddress is not null && ipAddress.Length > 64)
        {
            ipAddress = ipAddress[..64];
        }

        var auditEntries = new List<AuditLog>();

        foreach (var entry in dbContext.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var clrType = entry.Metadata.ClrType;
            if (entry.Entity is Domain.Admissions.AdmissionOperation || ExcludedEntityTypes.Contains(clrType))
            {
                continue;
            }

            var action = ResolveAction(entry);
            var changes = ExtractPropertyChanges(entry);
            var payload = AuditPayloadBuilder.Build(action, changes);

            if (action == AuditAction.Updated && !payload.HasChanges)
            {
                continue;
            }

            var entityName = clrType.Name;
            if (entityName.Length > 100)
            {
                entityName = entityName[..100];
            }

            var entityId = ResolveEntityId(entry);

            auditEntries.Add(new AuditLog
            {
                EntityName = entityName,
                EntityId = entityId,
                Action = action,
                OldValues = payload.OldValuesJson,
                NewValues = payload.NewValuesJson,
                ChangedBy = changedBy,
                OccurredAt = now,
                IpAddress = ipAddress
            });
        }

        if (auditEntries.Count > 0)
        {
            dbContext.Set<AuditLog>().AddRange(auditEntries);
        }
    }

    private static AuditAction ResolveAction(EntityEntry entry)
    {
        if (entry.State == EntityState.Added)
        {
            return AuditAction.Created;
        }

        if (entry.State == EntityState.Deleted)
        {
            return AuditAction.Deleted;
        }

        if (entry.Entity is ISoftDeletable)
        {
            var isDeletedProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == nameof(ISoftDeletable.IsDeleted));
            if (isDeletedProp is not null
                && isDeletedProp.OriginalValue is false
                && isDeletedProp.CurrentValue is true)
            {
                return AuditAction.Deleted;
            }
        }

        return AuditAction.Updated;
    }

    private static readonly HashSet<string> UserPiiProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(ApplicationUser.Email),
        nameof(ApplicationUser.NormalizedEmail),
        nameof(ApplicationUser.Phone),
        nameof(ApplicationUser.Address),
        nameof(ApplicationUser.PhoneNumber),
        nameof(ApplicationUser.FirstName),
        nameof(ApplicationUser.LastName),
        nameof(ApplicationUser.UserName),
        nameof(ApplicationUser.NormalizedUserName)
    };

    private static List<AuditPropertyChange> ExtractPropertyChanges(EntityEntry entry)
    {
        var changes = new List<AuditPropertyChange>();

        var isPrivateSiteSetting = entry.Entity is SiteSetting { IsPublic: false }
            || (entry.Entity is SiteSettingTranslation { SiteSetting: { IsPublic: false } });
        var isApplicationUser = entry.Entity is ApplicationUser;

        foreach (var prop in entry.Properties)
        {
            if (prop.IsTemporary)
            {
                continue;
            }

            var propName = prop.Metadata.Name;
            var oldValue = entry.State == EntityState.Added ? null : prop.OriginalValue;
            var newValue = entry.State == EntityState.Deleted ? null : prop.CurrentValue;

            if ((isPrivateSiteSetting && string.Equals(propName, nameof(SiteSetting.Value), StringComparison.OrdinalIgnoreCase))
                || (isApplicationUser && UserPiiProperties.Contains(propName)))
            {
                if (oldValue is not null) oldValue = AuditPayloadBuilder.RedactedValue;
                if (newValue is not null) newValue = AuditPayloadBuilder.RedactedValue;
            }

            changes.Add(new AuditPropertyChange(propName, oldValue, newValue));
        }

        return changes;
    }

    private static string ResolveEntityId(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null || key.Properties.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>(key.Properties.Count);
        foreach (var keyProp in key.Properties)
        {
            var propEntry = entry.Property(keyProp.Name);
            var val = propEntry.CurrentValue ?? propEntry.OriginalValue;
            parts.Add(val?.ToString() ?? string.Empty);
        }

        var id = string.Join(",", parts);
        return id.Length > 100 ? id[..100] : id;
    }
}
