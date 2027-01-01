namespace LeaveManagement.Identity.Contracts;

/// <summary>Whether people can sign in with an account of the company.</summary>
/// <param name="IsEnabled">Whether it is set up.</param>
/// <param name="Name">What the button says, such as Microsoft.</param>
public sealed record CompanySignInResponse(bool IsEnabled, string Name);

/// <param name="Url">Where the browser has to go next.</param>
public sealed record CompanySignInStartResponse(string Url);

/// <summary>Request to connect the own user with a company account.</summary>
public sealed record LinkCompanyAccountRequest(string CurrentPassword);

/// <summary>The company account of the signed-in user.</summary>
/// <param name="Email">Its email address, when the provider told it.</param>
/// <param name="LinkedAt">UTC time of connecting it.</param>
public sealed record CompanyAccountResponse(string? Email, DateTime LinkedAt);

/// <summary>Request to look at an invitation before registering.</summary>
public sealed record CheckInvitationRequest(string RegisterKey);

/// <summary>What an invitation is for.</summary>
/// <param name="Role">The role it gives.</param>
/// <param name="Name">For whom it is, when HR wrote it.</param>
/// <param name="HasManager">Whether HR chose the manager already.</param>
/// <param name="Departments">The departments to choose from. Empty when HR has no list, and then any name is fine.</param>
public sealed record InvitationCheckResponse(string Role, string? Name, bool HasManager, IReadOnlyList<string> Departments);
