using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Auth;

public sealed record LoginRequest
{
    [Required, StringLength(256, MinimumLength = 1)]
    public string UserName { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 1)]
    public string Password { get; init; } = string.Empty;
}

public sealed record BootstrapAdminRequest
{
    [Required, StringLength(256, MinimumLength = 1)]
    public string BootstrapKey { get; init; } = string.Empty;

    [Required, StringLength(256, MinimumLength = 3)]
    public string UserName { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 12)]
    public string Password { get; init; } = string.Empty;
}

public sealed record AuthenticatedUserResponse(
    int UserId,
    string UserName,
    int? EmployeeId,
    IReadOnlyList<string> Roles,
    IReadOnlyList<WarehouseScopeResponse> WarehouseScopes,
    IReadOnlyList<string> FunctionalPermissions);

public sealed record LoginResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    AuthenticatedUserResponse User);

public sealed record WarehouseScopeResponse(
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string AssignmentRole);
