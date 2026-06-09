namespace LeaveManagement.API.Auth.Contracts;

public sealed record AuthResponse(string AccessToken, string RefreshToken);
