namespace LeaveManagement.Shared.Api;

public static class CsvField
{
    /// <summary>In quotes, and never as a formula that Excel would run.</summary>
    public static string Of(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        return $"\"{safe.Replace("\"", "\"\"")}\"";
    }
}
