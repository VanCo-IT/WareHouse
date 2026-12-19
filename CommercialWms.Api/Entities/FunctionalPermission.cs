namespace CommercialWms.Api.Entities;

public sealed class FunctionalPermission
{
    public string Code { get; set; } = null!;
    public string ModuleCode { get; set; } = null!;
    public string ModuleName { get; set; } = null!;
    public string ActionName { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public string? ControllerName { get; set; }
    public string? EndpointActionName { get; set; }
}

public sealed class FunctionalPermissionRoleGrant
{
    public string RoleType { get; set; } = null!;
    public string RoleName { get; set; } = null!;
    public string PermissionCode { get; set; } = null!;
    public bool IsGranted { get; set; }
}

public sealed class FunctionalPermissionUserOverride
{
    public int UserId { get; set; }
    public string PermissionCode { get; set; } = null!;
    public bool IsGranted { get; set; }
}

public static class FunctionalPermissionRoleTypes
{
    public const string System = "System";
    public const string Warehouse = "Warehouse";
}
