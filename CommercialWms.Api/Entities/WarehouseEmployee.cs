namespace CommercialWms.Api.Entities;

public sealed class WarehouseEmployee
{
    public long WarehouseEmployeeId { get; set; }
    public int WarehouseId { get; set; }
    public int EmployeeId { get; set; }
    public string AssignmentRole { get; set; } = WarehouseAssignmentRoles.Staff;
    public DateOnly AssignedFrom { get; set; }
    public DateOnly? AssignedTo { get; set; }
}

public static class WarehouseAssignmentRoles
{
    public const string Manager = "Manager";
    public const string Staff = "Staff";
    public const string QualityControl = "QualityControl";

    public static bool IsValid(string value) =>
        value is Manager or Staff or QualityControl;
}
