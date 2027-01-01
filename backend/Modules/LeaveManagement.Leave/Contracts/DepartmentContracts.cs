namespace LeaveManagement.Leave.Contracts;

/// <summary>A department.</summary>
/// <param name="Id">Identifier of the department.</param>
/// <param name="Name">Its name.</param>
/// <param name="People">How many employees and managers are in it.</param>
public sealed record DepartmentResponse(Guid Id, string Name, int People);

/// <summary>Request to add or rename a department.</summary>
public sealed record SaveDepartmentRequest(string Name);
