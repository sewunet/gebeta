namespace Gebeta.Core.Contracts;

public sealed record EmployeeDto(
    Guid Id,
    Guid CompanyId,
    string Number,
    string FirstName,
    string FatherName,
    string? GrandfatherName,
    string FullName,
    string Gender,
    DateOnly DateOfJoining,
    DateOnly? DateOfLeaving,
    string Status,
    string? Tin);

/// <summary>Published when an employee is added, so Payroll, HR and others can set up their records.</summary>
public sealed record EmployeeCreated(Guid EmployeeId, Guid CompanyId, string Number, string FullName, DateOnly DateOfJoining, DateTimeOffset OccurredAt);

public sealed record EmployeeLeft(Guid EmployeeId, Guid CompanyId, string Number, DateOnly DateOfLeaving, DateTimeOffset OccurredAt);

/// <summary>
/// Another module asks Core to record that an employee left (HR, when a separation is completed): the leaving date is set and the employee becomes Left.
/// An employee already left is left as is.
/// </summary>
public sealed record EmployeeLeavingRequested(Guid EmployeeId, DateOnly DateOfLeaving, string SourceNumber, DateTimeOffset OccurredAt);
