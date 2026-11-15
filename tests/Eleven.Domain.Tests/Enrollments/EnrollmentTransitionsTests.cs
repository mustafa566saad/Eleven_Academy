using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class EnrollmentTransitionsTests
{
    [Theory]
    [InlineData(EnrollmentStatus.Active, EnrollmentAction.Suspend, EnrollmentStatus.Suspended)]
    [InlineData(EnrollmentStatus.Active, EnrollmentAction.Complete, EnrollmentStatus.Completed)]
    [InlineData(EnrollmentStatus.Active, EnrollmentAction.Cancel, EnrollmentStatus.Cancelled)]
    [InlineData(EnrollmentStatus.Suspended, EnrollmentAction.Reactivate, EnrollmentStatus.Active)]
    [InlineData(EnrollmentStatus.Suspended, EnrollmentAction.Cancel, EnrollmentStatus.Cancelled)]
    public void Apply_ValidTransitions_ReturnsSuccessWithExpectedStatus(
        EnrollmentStatus currentStatus,
        EnrollmentAction action,
        EnrollmentStatus expectedStatus)
    {
        var result = EnrollmentTransitions.Apply(currentStatus, action);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expectedStatus);
    }

    [Theory]
    // Active invalid
    [InlineData(EnrollmentStatus.Active, EnrollmentAction.Reactivate)]
    // Suspended invalid
    [InlineData(EnrollmentStatus.Suspended, EnrollmentAction.Suspend)]
    [InlineData(EnrollmentStatus.Suspended, EnrollmentAction.Complete)]
    // Completed terminal (all 4 actions invalid)
    [InlineData(EnrollmentStatus.Completed, EnrollmentAction.Suspend)]
    [InlineData(EnrollmentStatus.Completed, EnrollmentAction.Reactivate)]
    [InlineData(EnrollmentStatus.Completed, EnrollmentAction.Complete)]
    [InlineData(EnrollmentStatus.Completed, EnrollmentAction.Cancel)]
    // Cancelled terminal (all 4 actions invalid)
    [InlineData(EnrollmentStatus.Cancelled, EnrollmentAction.Suspend)]
    [InlineData(EnrollmentStatus.Cancelled, EnrollmentAction.Reactivate)]
    [InlineData(EnrollmentStatus.Cancelled, EnrollmentAction.Complete)]
    [InlineData(EnrollmentStatus.Cancelled, EnrollmentAction.Cancel)]
    public void Apply_InvalidTransitions_ReturnsConflictFailure(
        EnrollmentStatus currentStatus,
        EnrollmentAction action)
    {
        var result = EnrollmentTransitions.Apply(currentStatus, action);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Enrollment.InvalidTransition");
        result.Error.Type.Should().Be(ErrorType.Conflict);
        result.Error.Description.Should().Contain(currentStatus.ToString());
        result.Error.Description.Should().Contain(action.ToString());
    }

    [Fact]
    public void Apply_MatrixExhaustiveness_CoversAllCombinations()
    {
        var allStatuses = Enum.GetValues<EnrollmentStatus>();
        var allActions = Enum.GetValues<EnrollmentAction>();

        var validCombinations = new HashSet<(EnrollmentStatus, EnrollmentAction)>
        {
            (EnrollmentStatus.Active, EnrollmentAction.Suspend),
            (EnrollmentStatus.Active, EnrollmentAction.Complete),
            (EnrollmentStatus.Active, EnrollmentAction.Cancel),
            (EnrollmentStatus.Suspended, EnrollmentAction.Reactivate),
            (EnrollmentStatus.Suspended, EnrollmentAction.Cancel)
        };

        foreach (var status in allStatuses)
        {
            foreach (var action in allActions)
            {
                var result = EnrollmentTransitions.Apply(status, action);

                if (validCombinations.Contains((status, action)))
                {
                    result.IsSuccess.Should().BeTrue();
                }
                else
                {
                    result.IsFailure.Should().BeTrue();
                    result.Error.Code.Should().Be("Enrollment.InvalidTransition");
                }
            }
        }
    }
}
