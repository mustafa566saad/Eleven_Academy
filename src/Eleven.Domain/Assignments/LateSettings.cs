namespace Eleven.Domain.Assignments;

public record LateSettings(
    LatePolicy Policy,
    decimal PenaltyPercentPerDay,
    decimal MaxPenaltyPercent);
