using System.Globalization;
using System.Text.RegularExpressions;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

internal sealed partial class LeaveTypeService(ILeaveTypeRepository repository, ITransactionRunner transactions)
{
    private const decimal MaxDays = 365m;
    public const string InvalidValues = "Leave type values must be between 0 and 365, and days in 0.5-day steps";
    public const string Exists = "This leave type exists already";
    public const string BuiltIn = "Annual, sick, personal, and compensatory leave follow the leave policy";
    public const string BalanceKindFixed = "A leave type cannot get or lose its balance later";
    public static readonly string InvalidName =
        $"The English name needs 2 to {LeaveTypeDefinition.MaxNameLength} letters, and may have spaces and hyphens";
    public static readonly string InvalidThaiName =
        $"The Thai name is missing or longer than {LeaveTypeDefinition.MaxThaiNameLength} characters";

    public async Task<IReadOnlyList<LeaveTypeResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return [.. (await repository.ListAsync(cancellationToken)).Select(ToResponse)];
    }

    public async Task<LeaveOperationResult<LeaveTypeResponse>> CreateAsync(
        Guid hrAdminUserId,
        CreateLeaveTypeRequest request,
        CancellationToken cancellationToken)
    {
        var name = NormalizeName(request.Name);
        if (name.Length is < 2 or > LeaveTypeDefinition.MaxNameLength || !NamePattern().IsMatch(name))
        {
            return LeaveOperationResult<LeaveTypeResponse>.BadRequest(InvalidName);
        }

        if (CheckRules(request.ThaiName, request.DefaultDays, request.MinNoticeDays, request.AttachmentThresholdDays) is { } invalid)
        {
            return LeaveOperationResult<LeaveTypeResponse>.BadRequest(invalid);
        }

        return await transactions.RunAsync(async token =>
        {
            var profiles = await repository.LockAllProfilesAsync(token);
            // The calendar uses this word for leave of colleagues, whose type is hidden
            if (name == TeamCalendarEntry.Away || await repository.FindAsync(name, token) is not null)
            {
                return LeaveOperationResult<LeaveTypeResponse>.Conflict(Exists);
            }

            var leaveType = new LeaveTypeDefinition
            {
                Name = name,
                ThaiName = request.ThaiName.Trim(),
                DefaultDays = request.DefaultDays,
                MinNoticeDays = request.MinNoticeDays,
                AttachmentThresholdDays = request.AttachmentThresholdDays,
                CountsForTeamLimit = request.CountsForTeamLimit,
                CreatedAt = DateTime.UtcNow
            };
            repository.Add(leaveType);
            if (request.DefaultDays is { } days)
            {
                var source = new BalanceChangeSource(hrAdminUserId, leaveType.CreatedAt);
                foreach (var profile in profiles)
                {
                    profile.SetBalance(name, days, BalanceChangeReason.Entitlement, source);
                }
            }

            repository.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin added the leave type {name}: {Describe(leaveType)}."));

            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveTypeResponse>.Success(ToResponse(leaveType));
        }, cancellationToken);
    }

    /// <summary>Only for requests from now on, and default days only for new employees and the next rollover.</summary>
    public async Task<LeaveOperationResult<LeaveTypeResponse>> UpdateAsync(
        Guid hrAdminUserId,
        string name,
        UpdateLeaveTypeRequest request,
        CancellationToken cancellationToken)
    {
        if (CheckRules(request.ThaiName, request.DefaultDays, request.MinNoticeDays, request.AttachmentThresholdDays) is { } invalid)
        {
            return LeaveOperationResult<LeaveTypeResponse>.BadRequest(invalid);
        }

        if (await repository.FindAsync(name, cancellationToken) is not { } known)
        {
            return LeaveOperationResult<LeaveTypeResponse>.NotFound();
        }

        if (known.IsBuiltIn || await repository.FindForUpdateAsync(known.Name, cancellationToken) is not { } leaveType)
        {
            return LeaveOperationResult<LeaveTypeResponse>.Conflict(BuiltIn);
        }

        if (leaveType.DefaultDays is null != request.DefaultDays is null)
        {
            return LeaveOperationResult<LeaveTypeResponse>.Conflict(BalanceKindFixed);
        }

        var before = Describe(leaveType);
        leaveType.ThaiName = request.ThaiName.Trim();
        leaveType.DefaultDays = request.DefaultDays;
        leaveType.MinNoticeDays = request.MinNoticeDays;
        leaveType.AttachmentThresholdDays = request.AttachmentThresholdDays;
        leaveType.CountsForTeamLimit = request.CountsForTeamLimit;
        leaveType.IsActive = request.IsActive;
        if (Describe(leaveType) is var after && after != before)
        {
            repository.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin changed the leave type {leaveType.Name} from {before} to {after}."));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return LeaveOperationResult<LeaveTypeResponse>.Success(ToResponse(leaveType));
    }

    public static bool IsValidBalance(decimal days) => days is >= 0 and <= MaxDays && days * 2m % 1m == 0m;

    private static string? CheckRules(string? thaiName, decimal? defaultDays, int minNoticeDays, decimal attachmentThresholdDays)
    {
        if (string.IsNullOrWhiteSpace(thaiName) || thaiName.Trim().Length > LeaveTypeDefinition.MaxThaiNameLength)
        {
            return InvalidThaiName;
        }

        return IsValidBalance(defaultDays ?? 0) && IsValidBalance(attachmentThresholdDays) && minNoticeDays is >= 0 and <= 365
            ? null
            : InvalidValues;
    }

    /// <summary>"military  SERVICE" becomes "Military service", so the same name cannot exist twice.</summary>
    private static string NormalizeName(string? name)
    {
        var words = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z -]*$")]
    private static partial Regex NamePattern();

    private static string Describe(LeaveTypeDefinition type)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{type.ThaiName}, {(type.DefaultDays is { } days ? $"{days:0.#} days" : "no balance")}, {type.MinNoticeDays} days notice, file from {type.AttachmentThresholdDays:0.#} days, {(type.CountsForTeamLimit ? "in" : "not in")} the team limit, {(type.IsActive ? "active" : "hidden")}");
    }

    private static LeaveTypeResponse ToResponse(LeaveTypeDefinition type) => new(
        type.Name,
        type.ThaiName,
        type.DefaultDays,
        type.MinNoticeDays,
        type.AttachmentThresholdDays,
        type.CountsForTeamLimit,
        type.IsActive,
        type.IsBuiltIn);
}
