namespace LeaveManagement.Identity;

/// <summary>
/// Refuses passwords that are the first ones to be tried. Long sentences pass, and nobody has to use special characters,
/// because "Password1!" has them too.
/// </summary>
internal static class PasswordRules
{
    public const int MinLength = 8;
    public const string TooShort = "New password must be at least 8 characters.";
    public const string TooEasy = "This password is too easy to guess. Choose a less common one, such as a few words.";

    private static readonly string[] Rows =
    [
        "01234567890", "abcdefghijklmnopqrstuvwxyz", "qwertyuiop", "asdfghjkl", "zxcvbnm", "1q2w3e4r5t6y7u8i9o0p", "1qaz2wsx3edc4rfv5tgb"
    ];

    /// <summary>Words that alone, or with digits and signs around them, are no password.</summary>
    private static readonly HashSet<string> CommonWords =
    [
        "password", "passwort", "passw", "pass", "passcode", "admin", "administrator", "root", "user", "username", "login",
        "guest", "test", "testing", "demo", "default", "changeme", "change", "secret", "letmein", "welcome", "hello",
        "iloveyou", "love", "loveyou", "monkey", "dragon", "master", "football", "baseball", "superman", "batman",
        "sunshine", "princess", "shadow", "michael", "jordan", "charlie", "jessica", "ashley", "trustno", "freedom",
        "whatever", "starwars", "pokemon", "computer", "internet", "google", "facebook", "samsung", "company", "office",
        "employee", "manager", "hradmin", "leave", "leavemanagement", "spring", "summer", "autumn", "winter", "january",
        "february", "march", "april", "june", "july", "august", "september", "october", "november", "december", "monday",
        "friday", "sunday", "bangkok", "thailand", "sawasdee", "abc", "abcd", "abcabc", "qwerty", "qwertz", "azerty", "asdf", "zxcv"
    ];

    /// <summary>Returns why the password is not good enough, or null.</summary>
    public static string? Check(string? password, string? username = null)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinLength)
        {
            return TooShort;
        }

        var lower = password.ToLowerInvariant();
        return lower.Distinct().Count() < 4
               || IsRepeated(lower)
               || LongestRun(lower) >= lower.Length - 2
               || CommonWords.Contains(CoreOf(lower))
               || username is { Length: >= 4 } && lower.Contains(username.ToLowerInvariant(), StringComparison.Ordinal)
            ? TooEasy
            : null;
    }

    /// <summary>"12341234" is as easy as "1234".</summary>
    private static bool IsRepeated(string text)
    {
        return Enumerable.Range(1, 4).Any(length =>
            Enumerable.Range(length, text.Length - length).All(i => text[i] == text[i - length]));
    }

    /// <summary>The most characters that are next to each other on the keyboard or in the alphabet, in one direction.</summary>
    private static int LongestRun(string text)
    {
        var longest = 1;
        foreach (var row in Rows.SelectMany(row => new[] { row, new string([.. row.Reverse()]) }))
        {
            var run = 1;
            for (var i = 1; i < text.Length; i++)
            {
                run = row.Contains(text.Substring(i - 1, 2), StringComparison.Ordinal) ? run + 1 : 1;
                longest = Math.Max(longest, run);
            }
        }

        return longest;
    }

    /// <summary>"P@ssw0rd123!" becomes "password".</summary>
    private static string CoreOf(string text)
    {
        var letters = text.Trim([.. "0123456789 !@#$%^&*()-_=+.,?"]).Select(character => character switch
        {
            '@' or '4' => 'a',
            '0' => 'o',
            '1' or '!' => 'i',
            '3' => 'e',
            '$' or '5' => 's',
            '7' => 't',
            _ => character
        });
        return string.Concat(letters.Where(char.IsLetter));
    }
}
