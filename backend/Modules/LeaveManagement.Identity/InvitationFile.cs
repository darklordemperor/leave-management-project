using System.Text;
using LeaveManagement.Identity.Contracts;

namespace LeaveManagement.Identity;

/// <summary>Reads the people to invite from a table: name, role, and the username of the manager.</summary>
internal static class InvitationFile
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxRows = 500;
    public const int MaxNameLength = 200;

    /// <summary>All rows, also those with an error, or what is wrong with the whole file.</summary>
    public static (IReadOnlyList<InvitationRow> Rows, string? Error) Read(byte[] content)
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
        // Excel writes semicolons where a comma is the decimal separator
        var separator = lines[0].Contains(';') ? ';' : ',';
        var rows = new List<InvitationRow>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i].Replace(separator, ' ')))
            {
                continue;
            }

            var cells = Split(lines[i], separator);
            if (i == 0 && cells[0].Equals("name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (rows.Count == MaxRows)
            {
                return ([], $"The file has more than {MaxRows} people.");
            }

            rows.Add(ToRow(i + 1, cells));
        }

        return rows.Count == 0 ? ([], "The file has no people.") : (rows, null);
    }

    private static InvitationRow ToRow(int line, IReadOnlyList<string> cells)
    {
        var name = cells[0];
        var roleName = cells.ElementAtOrDefault(1) ?? string.Empty;
        var manager = cells.ElementAtOrDefault(2) is { Length: > 0 } username ? username : null;
        // Nobody should become an HR admin because of a line in a long file
        var isRole = Enum.TryParse<UserRole>(roleName, ignoreCase: true, out var role)
                     && role is UserRole.Manager or UserRole.Employee
                     && !char.IsAsciiDigit(roleName[0]);
        var error = name.Length is 0 or > MaxNameLength
            ? $"The name needs 1 to {MaxNameLength} characters."
            : !isRole
                ? "Role must be Manager or Employee."
                : role == UserRole.Manager && manager is not null
                    ? "Only employees can be assigned a manager."
                    : null;
        return new InvitationRow(line, name, isRole ? role.ToString() : roleName, manager, error);
    }

    private static List<string> Split(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"')
            {
                cell.Append(line[++i]);
            }
            else if (line[i] == '"')
            {
                quoted = !quoted;
            }
            else if (line[i] == separator && !quoted)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(line[i]);
            }
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }
}
