using Eleven.Domain.Notifications;
using FluentAssertions;

namespace Eleven.Domain.Tests.Notifications;

public class AnnouncementRulesTests
{
    [Fact]
    public void ValidateAudience_All_AllowsOnlyNullCohortAndNullRole()
    {
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.All, null, null).IsSuccess.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.All, null, "   ").IsSuccess.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.All, Guid.NewGuid(), null).IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.All, null, "Student").IsFailure.Should().BeTrue();
    }

    [Fact]
    public void ValidateAudience_Cohort_RequiresNonEmptyCohortIdAndNullRole()
    {
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Cohort, Guid.NewGuid(), null).IsSuccess.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Cohort, null, null).IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Cohort, Guid.Empty, null).IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Cohort, Guid.NewGuid(), "Student").IsFailure.Should().BeTrue();
    }

    [Fact]
    public void ValidateAudience_Role_RequiresRoleUpTo100CharsAndNullCohort()
    {
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, null, "Student").IsSuccess.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, null, new string('a', 100)).IsSuccess.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, null, null).IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, null, "   ").IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, null, new string('a', 101)).IsFailure.Should().BeTrue();
        AnnouncementRules.ValidateAudience(AnnouncementAudienceType.Role, Guid.NewGuid(), "Student").IsFailure.Should().BeTrue();
    }

    [Fact]
    public void CanEditAndCanPublish_ReturnTrueOnlyForDrafts()
    {
        AnnouncementRules.CanEdit(false).Should().BeTrue();
        AnnouncementRules.CanEdit(true).Should().BeFalse();
        AnnouncementRules.CanPublish(false).Should().BeTrue();
        AnnouncementRules.CanPublish(true).Should().BeFalse();
    }
}
