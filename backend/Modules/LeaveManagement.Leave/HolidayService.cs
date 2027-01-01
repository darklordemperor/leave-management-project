using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>Public holidays, and what a new one means for leave that exists already.</summary>
internal sealed class HolidayService(
    ITeamRepository repository,
    ILeaveRequestRepository requests,
    ILeaveTypeRepository types,
    IOutbox outbox,
    ITransactionRunner transactions)
{
    public Task<PublicHolidayResponse?> AddAsync(
        Guid hrAdminUserId,
        CreatePublicHolidayRequest request,
        CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            var now = DateTime.UtcNow;
            var profiles = await LockAllAsync(token);
            var holiday = new PublicHoliday
            {
                Id = Guid.NewGuid(),
                Date = request.Date,
                Name = request.Name.Trim(),
                CreatedAt = now
            };
            repository.AddHoliday(holiday);
            if (!await repository.TrySaveHolidayAsync(token))
            {
                return null;
            }

            var changed = await ReturnDaysAsync(hrAdminUserId, [holiday.Date], profiles, now, token);
            requests.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin added the public holiday {holiday.Name} on {holiday.Date:yyyy-MM-dd}."));
            await repository.SaveChangesAsync(token);
            return new PublicHolidayResponse(holiday.Id, holiday.Date, holiday.Name, holiday.CreatedAt, changed);
        }, cancellationToken);
    }

    /// <summary>Adds all holidays of the file that are missing, or none when something is wrong with it.</summary>
    public async Task<(ImportPublicHolidaysResponse? Result, string? Error)> ImportAsync(
        Guid hrAdminUserId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".csv" or ".ics") || file.Length > HolidayFile.MaxBytes)
        {
            return (null, "Choose a .csv or .ics file of at most 1 MB.");
        }

        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        var (holidays, error) = HolidayFile.Read(content.ToArray(), isCalendar: extension == ".ics");
        if (error is not null)
        {
            return (null, error);
        }

        var result = await transactions.RunAsync(async token =>
        {
            var now = DateTime.UtcNow;
            var profiles = await LockAllAsync(token);
            var added = await repository.AddMissingHolidaysAsync(holidays, now, token);
            var changed = 0;
            if (added.Count > 0)
            {
                changed = await ReturnDaysAsync(hrAdminUserId, added, profiles, now, token);
                requests.AddActivityLog(ActivityLog.ForSettings(
                    hrAdminUserId,
                    $"HR admin imported {added.Count} public holidays from {added.Min():yyyy-MM-dd} to {added.Max():yyyy-MM-dd}."));
                await repository.SaveChangesAsync(token);
            }

            return new ImportPublicHolidaysResponse(added.Count, holidays.Count - added.Count, changed);
        }, cancellationToken);
        return (result, null);
    }

    /// <summary>Leave that exists keeps its price: nobody has to pay for a day that was free when they asked.</summary>
    public Task<bool> DeleteAsync(Guid hrAdminUserId, Guid id, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            if (await repository.DeleteHolidayAsync(id, token) is not { } holiday)
            {
                return false;
            }

            requests.AddActivityLog(ActivityLog.ForSettings(
                hrAdminUserId, $"HR admin deleted the public holiday {holiday.Name} on {holiday.Date:yyyy-MM-dd}."));
            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Everybody, before the holiday is saved: requests that were counted without it are finished then, and those after it
    /// see it. Otherwise a request at the same moment would pay for the holiday.
    /// </summary>
    private async Task<Dictionary<Guid, EmployeeProfile>> LockAllAsync(CancellationToken cancellationToken)
    {
        return (await types.LockAllProfilesAsync(cancellationToken)).ToDictionary(profile => profile.UserId);
    }

    /// <summary>Returns how many requests cost less now.</summary>
    private async Task<int> ReturnDaysAsync(
        Guid hrAdminUserId,
        IReadOnlyCollection<DateOnly> added,
        Dictionary<Guid, EmployeeProfile> profiles,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var workingDays = added.Where(LeaveRequest.IsWorkingDay).ToList();
        if (workingDays.Count == 0)
        {
            return 0;
        }

        var affected = await requests.LockActiveBetweenAsync(workingDays.Min(), workingDays.Max(), cancellationToken);
        if (affected.Count == 0)
        {
            return 0;
        }

        var holidays = await repository.ListHolidayDatesAsync(
            affected.Min(request => request.StartDate), affected.Max(request => request.EndDate), cancellationToken);
        var changed = 0;
        foreach (var request in affected)
        {
            if (!profiles.TryGetValue(request.EmployeeId, out var profile)
                || request.DaysToReturn(workingDays, holidays, profile.BalanceYear) is not { Count: > 0 } returned)
            {
                continue;
            }

            var source = new BalanceChangeSource(hrAdminUserId, now, request.Id);
            var charged = request.ChargedDays(profile.BalanceYear).ToDictionary();
            foreach (var (year, days) in returned)
            {
                charged[year] -= days;
                profile.GiveDaysBack(request.LeaveType, year, days, BalanceChangeReason.HolidayReturned, source);
            }

            request.Charge(charged);
            request.UpdatedAt = now;
            requests.AddActivityLog(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = hrAdminUserId,
                Action = ActivityAction.LeaveDaysReturned,
                Message = string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{returned.Values.Sum():0.#} days less for {request.LeaveType} leave of {profile.FullName} from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}, because of a new public holiday."),
                CreatedAt = now,
                LeaveRequestId = request.Id
            });
            outbox.Add(LeaveEvent.From(
                request, LeaveEventType.DaysReturned, now, returnedDays: returned.Values.Sum()));
            changed++;
        }

        return changed;
    }
}
