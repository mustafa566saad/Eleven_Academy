namespace Eleven.Infrastructure.Notifications;

public sealed class NotificationJobOptions
{
    public const string SectionName = "Notifications";

    public bool InstallmentJobEnabled { get; set; } = true;
    public int DueSoonLeadDays { get; set; } = 3;
    public int IntervalHours { get; set; } = 24;
}
