using System.Net;

namespace Eleven.Domain.Notifications;

public sealed record NotificationContent(
    string Title,
    string Message,
    string EmailSubject,
    string EmailHtmlBody);

public static class NotificationMessageBuilder
{
    public const int MaxTitleLength = 200;
    public const int MaxMessageLength = 1000;

    public static NotificationContent ForAnnouncement(string title, string body)
    {
        var safeTitle = Truncate(title, MaxTitleLength);
        var safeMessage = Truncate(body, MaxMessageLength);
        var encodedTitle = WebUtility.HtmlEncode(title);
        var encodedBody = WebUtility.HtmlEncode(body);

        return new NotificationContent(
            safeTitle,
            safeMessage,
            safeTitle,
            $"<h2>{encodedTitle}</h2><p>{encodedBody}</p>");
    }

    public static NotificationContent ForEvaluationPublished(string rubricName, DateOnly evaluationDate)
    {
        var title = "New evaluation published";
        var message = Truncate(
            $"Your evaluation for '{rubricName}' ({evaluationDate:yyyy-MM-dd}) has been published.",
            MaxMessageLength);
        var encodedRubric = WebUtility.HtmlEncode(rubricName);

        return new NotificationContent(
            title,
            message,
            title,
            $"<p>Your evaluation for <strong>{encodedRubric}</strong> ({evaluationDate:yyyy-MM-dd}) has been published.</p>");
    }

    public static NotificationContent ForAssignmentCreated(string assignmentTitle, DateTimeOffset dueDateUtc)
    {
        var title = "New assignment posted";
        var dueStr = dueDateUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
        var message = Truncate(
            $"A new assignment '{assignmentTitle}' has been posted. Due: {dueStr}.",
            MaxMessageLength);
        var encodedTitle = WebUtility.HtmlEncode(assignmentTitle);

        return new NotificationContent(
            title,
            message,
            title,
            $"<p>A new assignment <strong>{encodedTitle}</strong> has been posted. Due: {dueStr}.</p>");
    }

    public static NotificationContent ForSubmissionGraded(string assignmentTitle, decimal finalScore, decimal maxScore)
    {
        var title = "Submission graded";
        var message = Truncate(
            $"Your submission for '{assignmentTitle}' has been graded: {finalScore:0.##} / {maxScore:0.##}.",
            MaxMessageLength);
        var encodedTitle = WebUtility.HtmlEncode(assignmentTitle);

        return new NotificationContent(
            title,
            message,
            title,
            $"<p>Your submission for <strong>{encodedTitle}</strong> has been graded: {finalScore:0.##} / {maxScore:0.##}.</p>");
    }

    public static NotificationContent ForInstallmentDueSoon(decimal remainingAmount, DateOnly dueDate)
    {
        var title = "Installment due soon";
        var message = $"An installment of {remainingAmount:0.00} EGP is due on {dueDate:yyyy-MM-dd}.";

        return new NotificationContent(
            title,
            message,
            title,
            $"<p>An installment of <strong>{remainingAmount:0.00} EGP</strong> is due on {dueDate:yyyy-MM-dd}.</p>");
    }

    public static NotificationContent ForInstallmentOverdue(decimal remainingAmount, DateOnly dueDate)
    {
        var title = "Installment overdue";
        var message = $"Your installment of {remainingAmount:0.00} EGP due on {dueDate:yyyy-MM-dd} is overdue.";

        return new NotificationContent(
            title,
            message,
            title,
            $"<p>Your installment of <strong>{remainingAmount:0.00} EGP</strong> due on {dueDate:yyyy-MM-dd} is overdue.</p>");
    }

    private static string Truncate(string? value, int maxLength)
    {
        var text = value ?? string.Empty;
        if (text.Length <= maxLength)
        {
            return text;
        }

        return string.Concat(text.AsSpan(0, maxLength - 3), "...");
    }
}
