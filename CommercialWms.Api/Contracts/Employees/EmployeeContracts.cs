using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Employees;

public sealed record EmployeeCreateRequest
{
    [Required, StringLength(30, MinimumLength = 1)]
    public string EmployeeCode { get; init; } = string.Empty;

    [Required, StringLength(150, MinimumLength = 1)]
    public string FullName { get; init; } = string.Empty;

    [EmailAddress, StringLength(150)]
    public string? Email { get; init; }

    [StringLength(30)]
    public string? Phone { get; init; }

    [StringLength(100)]
    public string? JobTitle { get; init; }
}

public sealed record EmployeeUpdateRequest
{
    [Required, StringLength(150, MinimumLength = 1)]
    public string FullName { get; init; } = string.Empty;

    [EmailAddress, StringLength(150)]
    public string? Email { get; init; }

    [StringLength(30)]
    public string? Phone { get; init; }

    [StringLength(100)]
    public string? JobTitle { get; init; }

    public bool IsActive { get; init; }
}

public sealed record EmployeeResponse(
    int EmployeeId,
    string EmployeeCode,
    string FullName,
    string? Email,
    string? Phone,
    string? JobTitle,
    bool IsActive);
