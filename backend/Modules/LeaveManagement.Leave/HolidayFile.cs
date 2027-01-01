using System.Globalization;
using System.Text;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <summary>Reads public holidays from a table (.csv with date and name) or a calendar (.ics).</summary>
internal static class HolidayFile
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxHolidays = 1000;

    /// <summary>A Buddhist year such as 2570 would be a date nobody ever reaches.</summary>
    private const int MinYear = 2000;
    private const int MaxYear = 2100;

    /// <summary>Either all holidays of the file, each date once, or what is wrong with it.</summary>
    public static (IReadOnlyList<(DateOnly Date, string Name)> Holidays, string? Error) Read(byte[] content, bool isCalendar)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return ([], "Save the file as UTF-8 and try again.");
        }

        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var holidays = new Dictionary<DateOnly, string>();
        var error = isCalendar ? ReadCalendar(lines, holidays) : ReadTable(lines, holidays);
        if (error is null && holidays.Count is 0 or > MaxHolidays)
        {
            error = holidays.Count == 0
                ? "The file has no holidays."
                : $"The file has more than {MaxHolidays} holidays.";
        }

        return error is null ? ([.. holidays.Select(holiday => (holiday.Key, holiday.Value))], null) : ([], error);
    }

    private static string? ReadTable(string[] lines, Dictionary<DateOnly, string> holidays)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            // Excel writes semicolons where a comma is the decimal separator. A date has neither
            var end = lines[i].IndexOfAny([',', ';']);
            var date = Unquote(end < 0 ? lines[i] : lines[i][..end]);
            if (i == 0 && !date.Any(char.IsAsciiDigit))
            {
                continue;
            }

            if (!TryReadDate(date, "yyyy-MM-dd", out var day))
            {
                return WrongDate(i);
            }

            if (Add(holidays, day, day, end < 0 ? string.Empty : Unquote(lines[i][(end + 1)..]), i) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static string? ReadCalendar(string[] lines, Dictionary<DateOnly, string> holidays)
    {
        DateOnly? start = null;
        DateOnly? last = null;
        var name = string.Empty;
        var cancelled = false;
        var inEvent = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var number = i;
            var line = lines[i];
            // A long line goes on in the next one, which then starts with a space
            while (i + 1 < lines.Length && lines[i + 1] is [' ' or '\t', ..])
            {
                line += lines[++i][1..];
            }

            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            // Parameters such as ;VALUE=DATE come after the name
            var property = line[..colon].Split(';')[0].ToUpperInvariant();
            var value = line[(colon + 1)..].Trim();
            if (property == "BEGIN" && value == "VEVENT")
            {
                (inEvent, start, last, name, cancelled) = (true, null, null, string.Empty, false);
                continue;
            }

            if (!inEvent)
            {
                continue;
            }

            switch (property)
            {
                case "DTSTART" or "DTEND":
                    if (value.Length < 8 || !TryReadDate(value[..8], "yyyyMMdd", out var day))
                    {
                        return WrongDate(number);
                    }

                    if (property == "DTSTART")
                    {
                        start = day;
                    }
                    else
                    {
                        // The end is the first moment after the event
                        last = value.Length == 8 || value[8..].StartsWith("T000000", StringComparison.Ordinal)
                            ? day.AddDays(-1)
                            : day;
                    }

                    break;
                case "SUMMARY":
                    name = value.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
                    break;
                case "STATUS":
                    cancelled = value == "CANCELLED";
                    break;
                case "RRULE":
                    return $"Line {number + 1}: repeating events are not supported.";
                case "END" when value == "VEVENT":
                    inEvent = false;
                    if (cancelled)
                    {
                        break;
                    }

                    if (start is not { } first)
                    {
                        return WrongDate(number);
                    }

                    if (Add(holidays, first, last > first ? last.Value : first, name, number) is { } error)
                    {
                        return error;
                    }

                    break;
            }
        }

        return null;
    }

    /// <summary>The first name of a date stays.</summary>
    private static string? Add(Dictionary<DateOnly, string> holidays, DateOnly from, DateOnly to, string name, int line)
    {
        name = name.Trim();
        if (name.Length is 0 or > PublicHoliday.MaxNameLength)
        {
            return $"Line {line + 1}: the name is missing or longer than {PublicHoliday.MaxNameLength} characters.";
        }

        for (var date = from; date <= to && holidays.Count <= MaxHolidays; date = date.AddDays(1))
        {
            holidays.TryAdd(date, name);
        }

        return null;
    }

    private static bool TryReadDate(string text, string format, out DateOnly date)
    {
        return DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            && date.Year is >= MinYear and <= MaxYear;
    }

    private static string WrongDate(int line)
    {
        return $"Line {line + 1}: the date must look like 2027-04-13 and be between {MinYear} and {MaxYear}.";
    }

    private static string Unquote(string field)
    {
        field = field.Trim();
        return field is ['"', .., '"'] ? field[1..^1].Replace("\"\"", "\"") : field;
    }
}
