using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Auth;

public sealed record AdminUserCreateRequest
{
    [Range(1, int.MaxValue)]
    public int EmployeeId { get; init; }

    [Required, StringLength(256, MinimumLength = 3)]
    public string UserName { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 12)]
    public string Password { get; init; } = string.Empty;

    [RegularExpression("^(|AreaManager|Accounting)$")]
    public string SystemRole { get; init; } = string.Empty;
}

public sealed record AdminUserResponse(
    int UserId,
    string UserName,
    int? EmployeeId,
    string? EmployeeCode,
    string? EmployeeName,
    string[] SystemRoles,
    bool IsActive);

public sealed record AdminUserUpdateRequest
{
    [Required]
    public bool? IsActive { get; init; }

    [StringLength(128, MinimumLength = 12)]
    public string? NewPassword { get; init; }
}
