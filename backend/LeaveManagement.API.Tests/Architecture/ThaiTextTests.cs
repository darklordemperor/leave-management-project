using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace LeaveManagement.API.Tests.Architecture;

/// <summary>
/// Everything that the API says to people needs Thai in the frontend. This reads the sentences in the source of the modules,
/// and looks for them in i18n.th.ts.
/// </summary>
public sealed partial class ThaiTextTests
{
    /// <summary>Sentences that nobody sees in the app. Add one here only when that is true.</summary>
    private static readonly HashSet<string> Internal =
    [
        // The authenticator app shows it, and the calendar program and the emails have their own Thai
        "Leave Management", "Team Leave Calendar", "Public Holiday",
        // Only for the log, a trace, or other systems
        "The key is unknown or expired.", "The account is deactivated, or the token is no longer true.",
        "The API key is missing, wrong, or expired", "Push messages are off",
        "TWO_FACTOR_KEY changed since it was written",
        "Limit must be 1 to {PageRequest.MaxLimit}, and cursor the nextCursor of a page",
        // The text of a push message, which has its own Thai
        "A request is waiting for your decision", "There is news about your request", "You have a new notification",
        // Only the beginning of a sentence. i18n.store.spec.ts has the whole ones
        "HR admin", "Too many people of your team are away on ", "Leave is not possible on ",
        "These people already booked more leave in that year than they would get: ",
        "{TooMuchBooked}{string.Join(", "{type.Name} leave requires at least {type.MinNoticeDays}{NoticeTooShort}",
        "{name} ({department}, since {day:yyyy-MM-dd})",
        "{type.ThaiName}, {(type.DefaultDays is { } days ? $",
        "Your leave request from {leaveEvent.StartDate:yyyy-MM-dd} to {leaveEvent.EndDate:yyyy-MM-dd}",
        "{request.LeaveType} leave of {profile.FullName} from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}",
        "{overtime.Days:0.#} days off for overtime on {overtime.WorkedOn:yyyy-MM-dd}"
    ];

    /// <summary>What stands in a sentence for a value that is not simply a name, a number, or a date.</summary>
    private static readonly (string Value, string Sample)[] Samples =
    [
        ("{Title(role)}", "Manager"),
        ("{Describe(period)}", "from 2027-01-18 to 2027-01-19 for everybody (Inventory)"),
        ("{Describe(overtime)}", "1 days off for overtime on 2027-01-16"),
        ("{request}", "Your leave request from 2027-01-18 to 2027-01-19"),
        ("{period}", "Annual leave of Ann Lee from 2027-01-18 to 2027-01-19"),
        ("{(isManagerNow ? \"a manager\" : \"an employee\")}", "a manager"),
        ("{(change.IsActive ? \"reactivated\" : \"deactivated\")}", "reactivated")
    ];

    [Fact]
    public void Every_sentence_of_the_API_has_Thai()
    {
        var root = Root();
        var thai = new Translations(File.ReadAllText(
            Path.Combine(root, "frontend", "src", "app", "core", "i18n.th.ts")));
        var sentences = Directory.GetFiles(Path.Combine(root, "backend", "Modules"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           // The emails are in both languages already
                           && !file.EndsWith("EmailTemplate.cs", StringComparison.Ordinal)
                           && !file.EndsWith("EmailTemplates.cs", StringComparison.Ordinal))
            .SelectMany(file => SentencesIn(File.ReadAllText(file))
                .Select(sentence => (File: Path.GetFileName(file), Sentence: sentence)))
            .ToList();
        Assert.True(sentences.Count > 200, $"Only {sentences.Count} sentences found");

        var missing = sentences
            .Where(found => !Internal.Contains(found.Sentence)
                            // The leave policy in the activity log, which i18n.store.spec.ts has part by part
                            && !found.Sentence.StartsWith("{policy.DefaultAnnualDays", StringComparison.Ordinal)
                            && !thai.Has(found.Sentence))
            .Select(found => $"{found.File}: {found.Sentence}")
            .Distinct()
            .ToList();
        // xUnit would cut a long list
        Assert.True(missing.Count == 0, "Add Thai to i18n.th.ts for:\n" + string.Join('\n', missing));
    }

    [Fact]
    public void The_check_finds_sentences_and_notices_a_missing_one()
    {
        var sentences = SentencesIn("""
            // "A comment is no sentence"
            logger.LogError("Something broke for {Id}", id);
            .WithSummary("For developers only")
            throw new InvalidOperationException("Nobody sees this one");
            return ApiResults.BadRequest("Known text", "CODE");
            return ok ? ("Missing text", 1) : ($"Line {number + 1}: wrong on {day:yyyy-MM-dd}.", 2);
            """).ToList();
        Assert.Equal(["Known text", "Missing text", "Line {number + 1}: wrong on {day:yyyy-MM-dd}."], sentences);

        var thai = new Translations("""
            export const TH_API: Record<string, string> = {
              'Known text': 'ข้อความ',
            };
            const DAY = String.raw`(?<day>[\d-]+)`;
            export const TH_API_PATTERNS: [RegExp, string][] = [
              [new RegExp(`^Line (?<line>\\d+): wrong on ${DAY}\\.$`), 'บรรทัด'],
            ];
            """);
        Assert.Equal(["Missing text"], sentences.Where(sentence => !thai.Has(sentence)));
    }

    private static IEnumerable<string> SentencesIn(string source)
    {
        source = Comment().Replace(RawText().Replace(source, "\"\""), string.Empty);
        foreach (Match match in Text().Matches(source))
        {
            var text = match.Groups["text"].Value;
            // From the end of the statement before
            var start = source.LastIndexOfAny([';', '}'], Math.Max(0, match.Index - 1)) + 1;
            if (Sentence().IsMatch(Value().Replace(text, "X")) && !NotShown().IsMatch(source[start..match.Index]))
            {
                yield return text;
            }
        }
    }

    private static string Root([CallerFilePath] string thisFile = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));
    }

    /// <summary>The part of i18n.th.ts that is for texts of the API.</summary>
    private sealed class Translations
    {
        private readonly HashSet<string> texts;
        private readonly List<Regex> patterns;

        public Translations(string source)
        {
            source = source[source.IndexOf("export const TH_API:", StringComparison.Ordinal)..];
            var split = source.IndexOf("export const TH_API_PATTERNS", StringComparison.Ordinal);
            texts = [.. Key().Matches(source[..split]).Select(match => match.Groups["key"].Value.Replace("\\'", "'"))];
            var parts = Part().Matches(source[..split])
                .ToDictionary(match => match.Groups["name"].Value, match => match.Groups["pattern"].Value);
            patterns =
            [
                .. Pattern().Matches(source[split..]).Select(match => match.Groups["plain"] is { Success: true } plain
                    ? plain.Value.Replace("\\/", "/")
                    : PartName().Replace(
                        match.Groups["built"].Value.Replace(@"\\", @"\"), name => parts[name.Groups["name"].Value]))
                // JavaScript writes "any character" in a way that .NET does not know
                .Select(pattern => new Regex(pattern.Replace("[^]", @"[\s\S]")))
            ];
        }

        public bool Has(string sentence)
        {
            foreach (var (value, sample) in Samples)
            {
                sentence = sentence.Replace(value, sample);
            }

            return Filled(sentence).Any(text => texts.Contains(text) || patterns.Any(pattern => pattern.IsMatch(text)));
        }

        /// <summary>The sentence with a date, a number, or a name for each value, in every combination.</summary>
        private static IEnumerable<string> Filled(string sentence)
        {
            if (Value().Match(sentence) is not { Success: true } value)
            {
                return [sentence];
            }

            string[] samples = value.Value.Contains("yyyy") ? ["2027-01-18"] : value.Value.Contains("0.#") ? ["3"] : ["3", "Annual"];
            return samples.SelectMany(sample => Filled(sentence[..value.Index] + sample + sentence[(value.Index + value.Length)..]));
        }
    }

    [GeneratedRegex(@"\$?""""""[\s\S]*?""""""")]
    private static partial Regex RawText();

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"""(?<text>(?:[^""\\\n{]|\\.|\{[^}\n]*\})*)""")]
    private static partial Regex Text();

    /// <summary>More than one word, and it starts like a sentence.</summary>
    [GeneratedRegex(@"^[A-Z].*\w \S")]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\b(WithSummary|WithDescription|Log(Information|Warning|Error|Debug)|\w*Exception|description:|GiveUpAsync|sb\.AppendLine|ExecuteSql\w*|SqlQuery\S*)\s*\(?[^;]*$")]
    private static partial Regex NotShown();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Value();

    [GeneratedRegex(@"^  '(?<key>(?:[^'\\]|\\.)*)':", RegexOptions.Multiline)]
    private static partial Regex Key();

    [GeneratedRegex(@"const (?<name>\w+) = String\.raw`(?<pattern>[^`]*)`")]
    private static partial Regex Part();

    [GeneratedRegex(@"\[\s*(?:/(?<plain>\^.*?\$)/|new RegExp\(`(?<built>[^`]*)`)")]
    private static partial Regex Pattern();

    [GeneratedRegex(@"\$\{(?<name>\w+)\}")]
    private static partial Regex PartName();
}
