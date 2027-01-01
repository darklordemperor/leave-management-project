using System.Numerics;

namespace LeaveManagement.Leave.Domain;

/// <summary>
/// The days of the week on which somebody works, as one bit for each <see cref="DayOfWeek"/>, so that it fits into a column.
/// </summary>
internal static class WorkWeek
{
    public const int MondayToFriday = 0b0111110;

    public static bool Contains(int workWeek, DayOfWeek day) => (workWeek >> (int)day & 1) == 1;

    public static bool Contains(int workWeek, DateOnly day) => Contains(workWeek, day.DayOfWeek);

    public static int CountDays(int workWeek) => BitOperations.PopCount((uint)workWeek);

    /// <summary>The names of the days, from Monday on.</summary>
    public static IReadOnlyList<string> ToNames(int workWeek)
    {
        return
        [
            .. Enumerable.Range(1, 7)
                .Select(day => (DayOfWeek)(day % 7))
                .Where(day => Contains(workWeek, day))
                .Select(day => day.ToString())
        ];
    }

    /// <summary>Returns null when a name is unknown, or there is none.</summary>
    public static int? Parse(IReadOnlyCollection<string>? names)
    {
        if (names is null or { Count: 0 })
        {
            return null;
        }

        var workWeek = 0;
        foreach (var name in names)
        {
            // Without the digits, which Enum.TryParse takes too
            if (name is not { Length: > 0 } || !char.IsAsciiLetter(name[0])
                || !Enum.TryParse<DayOfWeek>(name, ignoreCase: true, out var day) || !Enum.IsDefined(day))
            {
                return null;
            }

            workWeek |= 1 << (int)day;
        }

        return workWeek;
    }
}
