using Eleven.Domain.Common;

namespace Eleven.Domain.Notifications;

public static class AnnouncementRules
{
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 4000;
    public const int MaxRoleNameLength = 100;

    public static Result ValidateAudience(
        AnnouncementAudienceType type,
        Guid? cohortId,
        string? roleName)
    {
        switch (type)
        {
            case AnnouncementAudienceType.All:
                if (cohortId.HasValue || !string.IsNullOrWhiteSpace(roleName))
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.InvalidAudience",
                        "Audience 'All' cannot specify a cohortId or roleName."));
                }

                return Result.Success();

            case AnnouncementAudienceType.Cohort:
                if (!cohortId.HasValue || cohortId.Value == Guid.Empty)
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.CohortRequired",
                        "AudienceCohortId is required when AudienceType is 'Cohort'."));
                }

                if (!string.IsNullOrWhiteSpace(roleName))
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.InvalidAudience",
                        "AudienceRoleName must be empty when AudienceType is 'Cohort'."));
                }

                return Result.Success();

            case AnnouncementAudienceType.Role:
                if (string.IsNullOrWhiteSpace(roleName))
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.RoleRequired",
                        "AudienceRoleName is required when AudienceType is 'Role'."));
                }

                if (roleName.Trim().Length > MaxRoleNameLength)
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.RoleTooLong",
                        $"AudienceRoleName cannot exceed {MaxRoleNameLength} characters."));
                }

                if (cohortId.HasValue)
                {
                    return Result.Failure(Error.Validation(
                        "Announcement.InvalidAudience",
                        "AudienceCohortId must be null when AudienceType is 'Role'."));
                }

                return Result.Success();

            default:
                return Result.Failure(Error.Validation(
                    "Announcement.InvalidAudience",
                    "Invalid announcement audience type."));
        }
    }

    public static bool CanEdit(bool isPublished) => !isPublished;

    public static bool CanPublish(bool isPublished) => !isPublished;
}
