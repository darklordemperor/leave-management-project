namespace LeaveManagement.Leave.Contracts;

/// <summary>Lets other modules write to the activity log of HR.</summary>
public interface IActivityRecorder
{
    /// <summary>Saved together with the other changes of the caller. The message is in English and has no secrets.</summary>
    void AddSettingsChange(Guid hrAdminUserId, string message);

    /// <summary>The same, for callers that have nothing else to save.</summary>
    Task SaveSettingsChangeAsync(Guid hrAdminUserId, string message, CancellationToken cancellationToken);
}
