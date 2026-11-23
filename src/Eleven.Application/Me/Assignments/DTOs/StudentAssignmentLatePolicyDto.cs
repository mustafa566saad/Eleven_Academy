using Eleven.Domain.Assignments;

namespace Eleven.Application.Me.Assignments.DTOs;

public sealed record StudentAssignmentLatePolicyDto(
    LatePolicy Policy,
    decimal PenaltyPercentPerDay,
    decimal MaxPenaltyPercent);
