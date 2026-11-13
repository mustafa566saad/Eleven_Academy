namespace Eleven.Domain.Enrollments;

public static class InstallmentScheduleGenerator
{
    public static IReadOnlyList<ScheduleItem> Generate(IReadOnlyList<decimal> amounts, DateOnly firstDueDate)
    {
        if (amounts is null)
        {
            throw new ArgumentNullException(nameof(amounts));
        }

        if (amounts.Count == 0)
        {
            return Array.Empty<ScheduleItem>();
        }

        var items = new List<ScheduleItem>(amounts.Count);
        int anchorDay = firstDueDate.Day;

        for (int i = 0; i < amounts.Count; i++)
        {
            int totalMonths = (firstDueDate.Year * 12 + (firstDueDate.Month - 1)) + i;
            int targetYear = totalMonths / 12;
            int targetMonth = (totalMonths % 12) + 1;
            int daysInMonth = DateTime.DaysInMonth(targetYear, targetMonth);
            int targetDay = Math.Min(anchorDay, daysInMonth);

            var dueDate = new DateOnly(targetYear, targetMonth, targetDay);
            items.Add(new ScheduleItem(i + 1, dueDate, amounts[i]));
        }

        return items;
    }
}

