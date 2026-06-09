namespace LeaveManagement.API.Auth.Contracts;

public sealed record RegisterRequest(
    string Username,
    string Password,
    string RegisterKey,
    string Role,
    string FirstName,
    string LastName,
    string Department);
