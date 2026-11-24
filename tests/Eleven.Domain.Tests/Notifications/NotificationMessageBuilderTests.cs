using Eleven.Domain.Notifications;
using FluentAssertions;

namespace Eleven.Domain.Tests.Notifications;

public class NotificationMessageBuilderTests
{
    [Fact]
    public void AllSixBuilders_ProduceNonEmptyFields()
    {
        var list = new[]
        {
            NotificationMessageBuilder.ForAnnouncement("Welcome", "Hello students"),
            NotificationMessageBuilder.ForEvaluationPublished("Speaking", new DateOnly(2026, 6, 10)),
            NotificationMessageBuilder.ForAssignmentCreated("Essay 1", new DateTimeOffset(2026, 6, 15, 20, 0, 0, TimeSpan.Zero)),
            NotificationMessageBuilder.ForSubmissionGraded("Essay 1", 85.5m, 100m),
            NotificationMessageBuilder.ForInstallmentDueSoon(500m, new DateOnly(2026, 6, 12)),
            NotificationMessageBuilder.ForInstallmentOverdue(500m, new DateOnly(2026, 6, 1))
        };

        foreach (var item in list)
        {
            item.Title.Should().NotBeNullOrWhiteSpace();
            item.Message.Should().NotBeNullOrWhiteSpace();
            item.EmailSubject.Should().NotBeNullOrWhiteSpace();
            item.EmailHtmlBody.Should().NotBeNullOrWhiteSpace();
            item.Title.Length.Should().BeLessThanOrEqualTo(NotificationMessageBuilder.MaxTitleLength);
            item.Message.Length.Should().BeLessThanOrEqualTo(NotificationMessageBuilder.MaxMessageLength);
        }
    }

    [Fact]
    public void ForAnnouncement_TruncatesLongTextAndHtmlEncodesOnlyEmailBody()
    {
        var longTitle = new string('T', 250);
        var longBody = new string('B', 1200);
        var truncated = NotificationMessageBuilder.ForAnnouncement(longTitle, longBody);

        truncated.Title.Should().HaveLength(200);
        truncated.Title.Should().EndWith("...");
        truncated.Message.Should().HaveLength(1000);
        truncated.Message.Should().EndWith("...");

        var xss = NotificationMessageBuilder.ForAnnouncement("<script>alert(1)</script>", "Body <b>raw</b>");
        xss.Message.Should().Be("Body <b>raw</b>");
        xss.EmailHtmlBody.Should().NotContain("<script>");
        xss.EmailHtmlBody.Should().Contain("&lt;script&gt;alert(1)&lt;/script&gt;");
        xss.EmailHtmlBody.Should().Contain("&lt;b&gt;raw&lt;/b&gt;");
    }
}
