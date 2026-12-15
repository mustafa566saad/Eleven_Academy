namespace Eleven.Domain.Notifications;

public enum AnnouncementAudienceType
{
    All = 0,
    Cohort = 1,
    Role = 2
}

public enum NotificationType
{
    AnnouncementPublished = 0,
    EvaluationPublished = 1,
    AssignmentCreated = 2,
    SubmissionGraded = 3,
    InstallmentDueSoon = 4,
    InstallmentOverdue = 5,
    Admission = 6
}
